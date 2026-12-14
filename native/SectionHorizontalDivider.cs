using System;
using System.IO;
using System.Linq;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
public static class SectionHorizontalDivider {
 public static void Confirm(BlockReference mark) {
  var (c,r)=SectionLabelAnchors.Bubble(mark);
  var lo=c-Vector3d.XAxis*r;var hi=c+Vector3d.XAxis*r;
  var shapes=new DBObjectCollection();mark.Explode(shapes);
  try {
   var lines=shapes.Cast<DBObject>().OfType<Line>().Where(l=>l.Visible&&IsDiameter(l.StartPoint,l.EndPoint,c,r)).ToArray();
   if(lines.Length!=1||!((Near(lines[0].StartPoint,lo)&&Near(lines[0].EndPoint,hi))||(Near(lines[0].EndPoint,lo)&&Near(lines[0].StartPoint,hi))))
      throw new InvalidDataException("Expected exactly one visible horizontal head divider");
  } finally {foreach(DBObject o in shapes)o.Dispose();}
 }
 static bool Plausible(Point3d a,Point3d b,Point3d c,double r)=>Math.Abs(a.DistanceTo(b)-2*r)<=.02*r && (a+(b-a)*.5).DistanceTo(c)<=.03*r;
 static bool Near(Point3d a,Point3d b)=>a.DistanceTo(b)<1e-5;
 static bool IsDiameter(Point3d a,Point3d b,Point3d c,double r)=>
   Math.Abs(a.DistanceTo(c)-r)<1e-5&&Math.Abs(b.DistanceTo(c)-r)<1e-5&&Near(a+(b-a)*.5,c);
 public static void Apply(BlockReference mark,Transaction tx) {
  var (c,r)=SectionLabelAnchors.Bubble(mark);
  try{Confirm(mark);return;}catch(InvalidDataException){}
  var t=mark.BlockTransform;var inv=t.Inverse();
  var record=(BlockTableRecord)tx.GetObject(mark.BlockTableRecord,OpenMode.ForRead);
  var ls=record.Cast<ObjectId>().Select(x=>tx.GetObject(x,OpenMode.ForRead)).OfType<Line>()
    .Where(l=>l.Visible&&Plausible(l.StartPoint.TransformBy(t),l.EndPoint.TransformBy(t),c,r)).ToArray();
  if(ls.Length!=1)throw new InvalidDataException("Unrecognized divider geometry: "+record.Name+" scale="+mark.ScaleFactors.X+" r="+r+" lines="+string.Join(";",record.Cast<ObjectId>().Select(id=>tx.GetObject(id,OpenMode.ForRead)).OfType<Line>().Select(l=>l.StartPoint.TransformBy(t)+".."+l.EndPoint.TransformBy(t))));
  var l=ls[0];var lo=c-Vector3d.XAxis*r;var hi=c+Vector3d.XAxis*r;
  var start=l.StartPoint.TransformBy(t);var end=l.EndPoint.TransformBy(t);
  if((Near(start,lo)&&Near(end,hi))||(Near(start,hi)&&Near(end,lo))){Confirm(mark);return;}
  if(!record.IsAnonymous||mark.DynamicBlockTableRecord==mark.BlockTableRecord)
    throw new InvalidDataException("Refuse to edit a shared master definition");
  var refs=record.GetBlockReferenceIds(true,true);
  if(refs.Count!=1||refs[0]!=mark.ObjectId)throw new InvalidDataException("Refuse to edit a reused anonymous definition");
  l.UpgradeOpen();l.StartPoint=lo.TransformBy(inv);l.EndPoint=hi.TransformBy(inv);
  mark.RecordGraphicsModified(true);
  Confirm(mark);
 }
}
