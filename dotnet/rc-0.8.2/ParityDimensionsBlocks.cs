#nullable enable
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;

// No command registrations, IO, application state, edit queue or transaction ownership.
// The caller owns working-copy authorization, commit/rollback, save, reopen and publication.
public static class R04NativeParity
{
    private static readonly StringComparer CI = StringComparer.OrdinalIgnoreCase;
    private const double Eps = 0.000001;
    public sealed record Effect(ObjectId[] AddedModel, ObjectId[] TouchedModel,
        string[] ChangedDefinitions, object? Inspection = null)
    {
        public int ModelDelta => AddedModel.Length;
    }
    private static readonly ObjectId[] None = Array.Empty<ObjectId>();
    private static readonly string[] NoDefinitions = Array.Empty<string>();

    public static bool Supports(string kind) => kind is "dim_aligned" or "dim_chain" or
        "block_define" or "block_insert" or "block_read" or "block_update_attributes";

    public static Effect Apply(Database db, Transaction tr, BlockTableRecord model, string kind, JsonElement op)
    {
        Need(model.ObjectId==SymbolUtilityServices.GetBlockModelSpaceId(db),"MODELSPACE_REQUIRED");
        Need(db.Insunits==UnitsValue.Millimeters,"WRITE_REQUIRES_MODEL_MM");
        switch(kind)
        {
            case "dim_aligned":
                Keys(op,"op","a","b","offset","layer","style");
                return Dims(db,tr,model,op,new[]{Pt(op.GetProperty("a")),Pt(op.GetProperty("b"))});
            case "dim_chain":
                Keys(op,"op","points","offset","layer","style");
                return Dims(db,tr,model,op,Arr(op.GetProperty("points"),2,32).Select(Pt).ToArray());
            case "block_define":
                Keys(op,"op","name","base","entities","attributes");
                return Define(db,tr,op);
            case "block_insert":
                Keys(op,"op","name","at","rotation_deg","scale","layer","values");
                return Insert(db,tr,model,op);
            case "block_read":
                Keys(op,"op","name","handle");
                Need(op.TryGetProperty("name",out var name)!=op.TryGetProperty("handle",out _),"SUPPLY_EXACTLY_NAME_OR_HANDLE");
                return new Effect(None,None,NoDefinitions,name.ValueKind!=JsonValueKind.Undefined
                    ? DefView(db,tr,Def(db,tr,Name(Str(name,64,false))))
                    : RefView(db,tr,Ref(db,tr,model,op,OpenMode.ForRead)));
            case "block_update_attributes":
                Keys(op,"op","handle","values","expected");
                return Update(db,tr,model,op);
            default: throw new InvalidOperationException("UNSUPPORTED_PARITY_OPERATION:"+kind);
        }
    }

    private static void Need(bool p,string label) {if(!p)throw new InvalidOperationException(label);}
    private static void Keys(JsonElement o,params string[] allow)
    {
        Need(o.ValueKind==JsonValueKind.Object,"EXPECTED_OBJECT");
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var p in o.EnumerateObject())Need(allow.Contains(p.Name,StringComparer.Ordinal)&&seen.Add(p.Name),"UNKNOWN_OR_DUPLICATE_FIELD:"+p.Name);
    }
    private static JsonElement[] Arr(JsonElement a,int min,int max)
    {
        Need(a.ValueKind==JsonValueKind.Array&&a.GetArrayLength()>=min&&a.GetArrayLength()<=max,"INVALID_ARRAY_SIZE");return a.EnumerateArray().ToArray();
    }
    private static double Num(JsonElement e,double min,double max)
    {
        Need(e.ValueKind==JsonValueKind.Number,"EXPECTED_NUMBER");var x=e.GetDouble();Need(double.IsFinite(x)&&x>=min&&x<=max,"INVALID_NUMBER");return x;
    }
    private static double OptionalNum(JsonElement e,string k,double min,double max,double defaultValue=0)=>
        e.TryGetProperty(k,out var v)?Num(v,min,max):defaultValue;
    private static double Rad(double x)=>Math.PI*x/180d;
    private static string Str(JsonElement e,int max,bool blank)
    {
        Need(e.ValueKind==JsonValueKind.String,"EXPECTED_STRING");
        var x=e.GetString()!;Need(x.Length<=max&&(blank||x.Length>0)
           &&!x.Any(char.IsControl)&&!x.Contains("%<",StringComparison.Ordinal)&&!x.Contains("%%",StringComparison.Ordinal)
           &&!x.Contains('\\'),"INVALID_LITERAL_TEXT");
        return x;
    }
    private static string Name(string s){Need(Regex.IsMatch(s,@"\A[A-Za-z][A-Za-z0-9_-]{0,63}\z",RegexOptions.CultureInvariant),"INVALID_BLOCK_NAME");return s;}
    private static string Tag(string s){Need(Regex.IsMatch(s,@"\A[A-Za-z0-9_]{1,32}\z",RegexOptions.CultureInvariant),"INVALID_ATTRIBUTE_TAG");return s.ToUpperInvariant();}
    private static Point3d Pt(JsonElement a)
    {var p=Arr(a,2,2);return new Point3d(Num(p[0],-1e8,1e8),Num(p[1],-1e8,1e8),0);}
    private static string Layer(Database db,Transaction tr,JsonElement op)
    {
        var s=op.TryGetProperty("layer",out var l)?Str(l,80,false):"0";
        Need(Regex.IsMatch(s,@"\A[A-Za-z0-9_ -]{1,80}\z")&&s.Trim()==s,"INVALID_LAYER");
        var lt=(LayerTable)tr.GetObject(db.LayerTableId,OpenMode.ForRead);
        Need(lt.Has(s),"UNKNOWN_LAYER");
        Need(!((LayerTableRecord)tr.GetObject(lt[s],OpenMode.ForRead)).IsLocked,"LAYER_LOCKED");
        return s;
    }
    private static ObjectId Style(Database db,Transaction tr,JsonElement op)
    {
        if(!op.TryGetProperty("style",out var x))return db.Dimstyle;
        var n=Str(x,80,false);
        Need(Regex.IsMatch(n,@"\A[A-Za-z0-9_ .-]{1,80}\z")&&n.Trim()==n,"INVALID_STYLE");
        var st=(DimStyleTable)tr.GetObject(db.DimStyleTableId,OpenMode.ForRead);Need(st.Has(n),"UNKNOWN_DIMSTYLE");return st[n];
    }
    private static ObjectId Append(Database db,Transaction tr,BlockTableRecord owner,Entity e,string layer)
    {
        e.Layer=layer;if(!owner.IsWriteEnabled)owner.UpgradeOpen();
        var id=owner.AppendEntity(e);tr.AddNewlyCreatedDBObject(e,true);return id;
    }
    private static Effect Dims(Database db,Transaction tr,BlockTableRecord model,JsonElement op,Point3d[] p)
    {
        var d=p[^1]-p[0];Need(d.Length>Eps,"DEGENERATE_BASELINE");var u=d.GetNormal();var n=new Vector3d(-u.Y,u.X,0);
        var off=Num(op.GetProperty("offset"),-1e6,1e6);Need(Math.Abs(off)>=.001,"DIM_OFFSET_REQUIRED");
        var layer=Layer(db,tr,op);var style=Style(db,tr,op);
        var total=0d;
        for(int i=1;i<p.Length;i++)
        {
            var v=p[i]-p[0];var s=v.DotProduct(u);
            Need(Math.Abs(v.DotProduct(n))<=Eps&&s-total>Eps,"CHAIN_POINTS_MUST_BE_COLLINEAR_ORDERED");
            total=s;
        }
        var outIds=new List<ObjectId>();
        for(int i=1;i<p.Length;i++)
        {
            var mid=p[i-1]+(p[i]-p[i-1])*.5+n*off;
            var dim=new AlignedDimension(p[i-1],p[i],mid,"",style);
            dim.SetDatabaseDefaults(db);dim.DimensionStyle=style;dim.Dimlfac=1;
            outIds.Add(Append(db,tr,model,dim,layer));
        }
        return new Effect(outIds.ToArray(),None,NoDefinitions);
    }
    private static Entity Primitive(Database db,JsonElement o,ref int vertices)
    {
        var k=Str(o.GetProperty("kind"),12,false); Entity en;
        switch(k)
        {
            case "line": Keys(o,"kind","a","b");var a=Pt(o.GetProperty("a"));var b=Pt(o.GetProperty("b"));Need(a.DistanceTo(b)>Eps,"ZERO_LENGTH_LINE");en=new Line(a,b);break;
            case "circle": Keys(o,"kind","center","radius");en=new Circle(Pt(o.GetProperty("center")),Vector3d.ZAxis,Num(o.GetProperty("radius"),.001,1e7));break;
            case "arc":
                Keys(o,"kind","center","radius","start_deg","end_deg");
                var s=Num(o.GetProperty("start_deg"),0,360);var e=Num(o.GetProperty("end_deg"),0,360);
                Need(e>s+Eps&&e-s<360-Eps,"INVALID_ARC_SWEEP");
                en=new Arc(Pt(o.GetProperty("center")),Num(o.GetProperty("radius"),.001,1e7),Rad(s),Rad(e));break;
            case "polyline":
                Keys(o,"kind","vertices","closed");var pp=Arr(o.GetProperty("vertices"),2,250).Select(Pt).ToArray();vertices+=pp.Length;Need(vertices<=500,"DEFINITION_VERTEX_BUDGET");
                var p=new Polyline(pp.Length);p.Closed=o.TryGetProperty("closed",out var c)&&c.GetBoolean();Need(!p.Closed||pp.Length>=3,"CLOSED_NEEDS_THREE_VERTICES");
                for(int i=0;i<pp.Length;i++){if(i>0)Need(pp[i].DistanceTo(pp[i-1])>Eps,"DUPLICATE_VERTEX");p.AddVertexAt(i,new Point2d(pp[i].X,pp[i].Y),0,0,0);}
                Need(!p.Closed||pp[^1].DistanceTo(pp[0])>Eps,"CLOSED_POLYLINE_DUPLICATE_END");
                en=p;break;
            case "text":
                Keys(o,"kind","at","height","text","rotation_deg");
                en=new DBText{Position=Pt(o.GetProperty("at")),Height=Num(o.GetProperty("height"),.001,1e6),TextString=Str(o.GetProperty("text"),200,false),Rotation=Rad(OptionalNum(o,"rotation_deg",-360,360))};break;
            default:throw new InvalidOperationException("UNSUPPORTED_DEFINITION_PRIMITIVE:"+k);
        }
        en.SetDatabaseDefaults(db);en.ColorIndex=0;return en;
    }
    private static Effect Define(Database db,Transaction tr,JsonElement op)
    {
        var name=Name(Str(op.GetProperty("name"),64,false));
        var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);Need(!bt.Has(name),"DEFINITION_EXISTS_NO_REDEFINE");
        var basepoint=op.TryGetProperty("base",out var a)?Pt(a):Point3d.Origin;
        var shapes=Arr(op.GetProperty("entities"),1,128);
        var specs=op.TryGetProperty("attributes",out var q)?Arr(q,0,64):Array.Empty<JsonElement>();
        if(!bt.IsWriteEnabled)bt.UpgradeOpen();
        var def=new BlockTableRecord{Name=name,Origin=basepoint,Units=UnitsValue.Millimeters};bt.Add(def);tr.AddNewlyCreatedDBObject(def,true);
        var tags=new HashSet<string>(CI);int vertices=0;
        foreach(var p in shapes)Append(db,tr,def,Primitive(db,p,ref vertices),"0");
        foreach(var x in specs)
        {
            Keys(x,"tag","prompt","default","at","height","rotation_deg","invisible","constant");
            var tag=Tag(Str(x.GetProperty("tag"),32,false));Need(tags.Add(tag),"DUPLICATE_ATTRIBUTE_TAG");
            var qd=new AttributeDefinition(Pt(x.GetProperty("at")),x.TryGetProperty("default",out var df)?Str(df,200,true):"",tag,x.TryGetProperty("prompt",out var pr)?Str(pr,80,true):tag,db.Textstyle);
            qd.SetDatabaseDefaults(db);qd.TextStyleId=db.Textstyle;qd.Height=Num(x.GetProperty("height"),.001,1e6);
            qd.Rotation=Rad(OptionalNum(x,"rotation_deg",-360,360));qd.Invisible=x.TryGetProperty("invisible",out var inv)&&inv.GetBoolean();
            qd.Constant=x.TryGetProperty("constant",out var ct)&&ct.GetBoolean();qd.ColorIndex=0;
            Append(db,tr,def,qd,"0");
        }
        return new Effect(None,None,new[]{name});
    }
    private static BlockTableRecord Def(Database db,Transaction tr,string name)
    {
        var bt=(BlockTable)tr.GetObject(db.BlockTableId,OpenMode.ForRead);Need(bt.Has(name),"UNKNOWN_DEFINITION");
        var b=(BlockTableRecord)tr.GetObject(bt[name],OpenMode.ForRead);GoodDef(b);return b;
    }
    private static void GoodDef(BlockTableRecord b)
    {
        Need(!b.IsLayout&&!b.IsAnonymous&&!b.IsFromExternalReference&&!b.IsFromOverlayReference&&!b.IsDependent&&
            !b.IsDynamicBlock,"LOCAL_STATIC_DEFINITION_REQUIRED");
    }
    private static SortedDictionary<string,string> Values(JsonElement v)
    {
        Need(v.ValueKind==JsonValueKind.Object,"ATTRIBUTE_MAP_REQUIRED");var r=new SortedDictionary<string,string>(CI);
        foreach(var x in v.EnumerateObject()){Need(r.Count<64,"TOO_MANY_ATTRIBUTES");Need(r.TryAdd(Tag(x.Name),Str(x.Value,200,true)),"DUPLICATE_ATTRIBUTE_TAG");}
        return r;
    }
    private static Dictionary<string,AttributeDefinition> AttributesDef(Transaction tr,BlockTableRecord def)
    {
        var r=new Dictionary<string,AttributeDefinition>(CI);
        foreach(ObjectId id in def)if(tr.GetObject(id,OpenMode.ForRead) is AttributeDefinition a)
        {Need(!a.IsMTextAttributeDefinition&&!a.HasFields,"M_TEXT_OR_FIELD_ATTRIBUTE_UNSUPPORTED");Need(r.Count<64&&r.TryAdd(Tag(a.Tag),a),"DUPLICATE_OR_EXCESS_ATTRIBUTE_DEFINITIONS");}
        return r;
    }
    private static Dictionary<string,AttributeReference> AttributesRef(Transaction tr,BlockReference br)
    {
        var r=new Dictionary<string,AttributeReference>(CI);
        foreach(ObjectId id in br.AttributeCollection)
        {
            var a=(AttributeReference)tr.GetObject(id,OpenMode.ForRead);
            Need(!a.IsMTextAttribute&&!a.HasFields,"M_TEXT_OR_FIELD_ATTRIBUTE_UNSUPPORTED");
            Need(r.Count<64&&r.TryAdd(Tag(a.Tag),a),"DUPLICATE_OR_EXCESS_ATTRIBUTE_REFERENCES");
        }
        return r;
    }
    private static Effect Insert(Database db,Transaction tr,BlockTableRecord m,JsonElement op)
    {
        var def=Def(db,tr,Name(Str(op.GetProperty("name"),64,false)));
        Need(def.Units==UnitsValue.Millimeters||def.Units==UnitsValue.Undefined,"UNIT_CONVERSION_NOT_SUPPORTED");
        var attrs=AttributesDef(tr,def);var values=op.TryGetProperty("values",out var j)?Values(j):new(CI);
        Need(values.Keys.All(x=>attrs.TryGetValue(x,out var a)&&!a.Constant),"UNKNOWN_OR_CONSTANT_ATTRIBUTE");
        var layer=Layer(db,tr,op);var scale=OptionalNum(op,"scale",.0001,10000,1);
        var br=new BlockReference(Pt(op.GetProperty("at")),def.ObjectId);br.SetDatabaseDefaults(db);
        br.Rotation=Rad(OptionalNum(op,"rotation_deg",-360,360));br.ScaleFactors=new Scale3d(scale);
        var id=Append(db,tr,m,br,layer);
        foreach(var a in attrs.Values.Where(x=>!x.Constant))
        {
            var ar=new AttributeReference();ar.SetDatabaseDefaults(db);ar.SetAttributeFromBlock(a,br.BlockTransform);
            if(values.TryGetValue(a.Tag,out var v))ar.TextString=v;
            br.AttributeCollection.AppendAttribute(ar);tr.AddNewlyCreatedDBObject(ar,true);
            if(ar.HorizontalMode!=TextHorizontalMode.TextLeft||ar.VerticalMode!=TextVerticalMode.TextBase)ar.AdjustAlignment(db);
        }
        return new Effect(new[]{id},None,NoDefinitions);
    }
    private static BlockReference Ref(Database db,Transaction tr,BlockTableRecord m,JsonElement op,OpenMode mode)
    {
        var h=Str(op.GetProperty("handle"),15,false);Need(Regex.IsMatch(h,@"\A[A-Fa-f0-9]{1,15}\z")&&Convert.ToInt64(h,16)>0,"INVALID_HANDLE");
        var e=tr.GetObject(db.GetObjectId(false,new Handle(Convert.ToInt64(h,16)),0),mode);
        Need(e is BlockReference&&!e.IsErased&&e.OwnerId==m.ObjectId,"MODELSPACE_BLOCK_REQUIRED");
        var b=(BlockReference)e;Need(!b.IsDynamicBlock&&b.GetType()==typeof(BlockReference),"STATIC_BLOCK_REFERENCE_REQUIRED");
        GoodDef((BlockTableRecord)tr.GetObject(b.BlockTableRecord,OpenMode.ForRead));return b;
    }
    private static Effect Update(Database db,Transaction tr,BlockTableRecord m,JsonElement op)
    {
        var b=Ref(db,tr,m,op,OpenMode.ForRead);
        var lt=(LayerTableRecord)tr.GetObject(b.LayerId,OpenMode.ForRead);Need(!lt.IsLocked,"LAYER_LOCKED");
        var attrs=AttributesRef(tr,b);var values=Values(op.GetProperty("values"));var old=Values(op.GetProperty("expected"));
        Need(values.Count>0&&values.Keys.SequenceEqual(old.Keys,CI),"EXPECTED_VALUE_REQUIRED_FOR_EACH_TAG");
        foreach(var item in values)
        {
            Need(attrs.TryGetValue(item.Key,out var a)&&!a.IsConstant,"UNKNOWN_OR_CONSTANT_ATTRIBUTE");
            Need(a!.TextString==old[item.Key],"ATTRIBUTE_COMPARE_AND_SWAP_MISMATCH:"+item.Key);
            Need(!((LayerTableRecord)tr.GetObject(a.LayerId,OpenMode.ForRead)).IsLocked,"ATTRIBUTE_LAYER_LOCKED");
        }
        b.UpgradeOpen();
        foreach(var item in values)
        {
            var a=attrs[item.Key];a.UpgradeOpen();a.TextString=item.Value;
            if(a.HorizontalMode!=TextHorizontalMode.TextLeft||a.VerticalMode!=TextVerticalMode.TextBase)a.AdjustAlignment(db);
        }
        b.RecordGraphicsModified(true);
        return new Effect(None,new[]{b.ObjectId},NoDefinitions);
    }

    private static double R(double x)=>Math.Round(x,7);
    private static double[] P(Point3d p)=>new[]{R(p.X),R(p.Y),R(p.Z)};
    private static double[] V(Vector3d p)=>new[]{R(p.X),R(p.Y),R(p.Z)};
    private static object DefView(Database db,Transaction tr,BlockTableRecord b) =>
        new{name=b.Name,origin=P(b.Origin),units=b.Units.ToString(),entities=b.Cast<ObjectId>().Count(),
            attributes=AttributesDef(tr,b).OrderBy(x=>x.Key,CI).Select(x=>new{tag=x.Key,value=x.Value.TextString,
                x.Value.Prompt,x.Value.Constant,x.Value.Invisible,at=P(x.Value.Position),height=R(x.Value.Height),rotation=R(x.Value.Rotation)}).ToArray()};
    private static object RefView(Database db,Transaction tr,BlockReference b)
    {
        var def=(BlockTableRecord)tr.GetObject(b.BlockTableRecord,OpenMode.ForRead);
        var defs=AttributesDef(tr,def);var attrs=AttributesRef(tr,b);
        return new {name=def.Name,at=P(b.Position),rotation=R(b.Rotation),normal=V(b.Normal),
            scale=new[]{R(b.ScaleFactors.X),R(b.ScaleFactors.Y),R(b.ScaleFactors.Z)},b.Layer,
            attributes=attrs.OrderBy(x=>x.Key,CI).Select(x=>new{tag=x.Key,value=x.Value.TextString,x.Value.Invisible,
                at=P(x.Value.Position),height=R(x.Value.Height),rotation=R(x.Value.Rotation)}).ToArray(),
            constants=defs.Where(x=>x.Value.Constant).OrderBy(x=>x.Key,CI).Select(x=>new{tag=x.Key,value=x.Value.TextString}).ToArray()};
    }

    // R04 Stamp(...) should call this first in both apply and reopen verification.
    public static bool TryStamp(Database db,Transaction tr,Entity e,out string? stamp)
    {
        object? data=e switch {
            AlignedDimension d=>new{kind="AlignedDimension",d.Layer,a=P(d.XLine1Point),b=P(d.XLine2Point),
                line=P(d.DimLinePoint),normal=V(d.Normal),measurement=R(d.Measurement),text=d.DimensionText,lfac=R(d.Dimlfac),
                style=((DimStyleTableRecord)tr.GetObject(d.DimensionStyle,OpenMode.ForRead)).Name},
            BlockReference b when b.GetType()==typeof(BlockReference)&&!b.IsDynamicBlock => RefView(db,tr,b),
            _=>null
        };
        stamp=data==null?null:JsonSerializer.Serialize(data);return stamp!=null;
    }

    // Call for each ChangedDefinitions name, before commit and again after reopen.
    // Verifies nested primitive geometry rather than only counting new Model-space INSERTs.
    public static string StampDefinition(Database db,Transaction tr,string name)
    {
        var b=Def(db,tr,name);
        object Snap(Entity e)=>e switch
        {
            AttributeDefinition a=>new{kind="AttributeDefinition",a.Layer,a.Tag,a.Invisible,a.Constant,a.Prompt,a.TextString,
                position=P(a.Position),height=R(a.Height),rotation=R(a.Rotation)},
            Line l=>new{kind="Line",l.Layer,a=P(l.StartPoint),b=P(l.EndPoint)},
            Circle c=>new{kind="Circle",c.Layer,center=P(c.Center),radius=R(c.Radius),normal=V(c.Normal)},
            Arc x=>new{kind="Arc",x.Layer,center=P(x.Center),radius=R(x.Radius),start=R(x.StartAngle),end=R(x.EndAngle),normal=V(x.Normal)},
            Polyline p=>new{kind="Polyline",p.Layer,p.Closed,points=Enumerable.Range(0,p.NumberOfVertices)
                .Select(i=>new{at=P(p.GetPoint3dAt(i)),bulge=R(p.GetBulgeAt(i)),startWidth=R(p.GetStartWidthAt(i)),endWidth=R(p.GetEndWidthAt(i))}).ToArray()},
            DBText d=>new{kind="DBText",d.Layer,at=P(d.Position),height=R(d.Height),rotation=R(d.Rotation),text=d.TextString},
            _=>throw new InvalidOperationException("DEFINITION_STAMP_UNSUPPORTED_ENTITY")
        };
        var entities=b.Cast<ObjectId>().Select(id=>JsonSerializer.Serialize(Snap((Entity)tr.GetObject(id,OpenMode.ForRead)))).OrderBy(x=>x,StringComparer.Ordinal).ToArray();
        return JsonSerializer.Serialize(new{b.Name,origin=P(b.Origin),units=b.Units.ToString(),entities});
    }
}
