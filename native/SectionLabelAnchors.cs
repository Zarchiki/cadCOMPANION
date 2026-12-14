using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.Geometry;
public static class SectionLabelAnchors {
 public static (Point3d center,double radius) Bubble(BlockReference mark) {
  var circles=new List<(Point3d center,double radius)>();
  void Read(BlockReference block,int depth) {
   if(depth>4)throw new InvalidDataException("Nested block limit");
   var entities=new DBObjectCollection();block.Explode(entities);
   try {
    foreach(DBObject obj in entities) {
     if(obj is Entity e && !e.Visible)continue;
     if(obj is BlockReference b)Read(b,depth+1);
     else if(obj is Circle c && !circles.Any(x=>x.center.DistanceTo(c.Center)<1e-7 && Math.Abs(x.radius-c.Radius)<1e-7))
       circles.Add((c.Center,c.Radius));
    }
   } finally { foreach(DBObject obj in entities)obj.Dispose(); }
  }
  Read(mark,0);
  if(circles.Count!=1||circles[0].radius<=0)throw new InvalidDataException("Expected one visible circular section head");
  return circles[0];
 }
 public static object Apply(BlockReference mark,Database db,Transaction tx,bool write) {
  var (center,r)=Bubble(mark);
  var labels=mark.AttributeCollection.Cast<ObjectId>().Select(id=>(AttributeReference)tx.GetObject(id,write?OpenMode.ForWrite:OpenMode.ForRead)).ToArray();
  if(labels.Length!=2||labels.Count(a=>a.Tag=="SEC")!=1||labels.Count(a=>a.Tag=="DWG")!=1)throw new InvalidDataException("Expected SEC and DWG");
  var result=new List<object>();
  foreach(var a in labels) {
    if(a.Invisible||a.IsMTextAttribute||!a.Normal.IsEqualTo(Vector3d.ZAxis)||String.IsNullOrWhiteSpace(a.TextString))throw new InvalidDataException("Unsupported section attribute "+a.Tag);
    var slot=center+Vector3d.YAxis*(a.Tag=="SEC"?r*.50:-r*.50);
    if(write) {
      a.Justify=AttachmentPoint.MiddleCenter;
      a.AlignmentPoint=slot;
      a.Rotation=0;
      a.AdjustAlignment(db);
    }
    var ext=a.GeometricExtents;
    var min=ext.MinPoint;var max=ext.MaxPoint;
    if(a.Justify!=AttachmentPoint.MiddleCenter||a.AlignmentPoint.DistanceTo(slot)>1e-6||Math.Abs(a.Rotation)>1e-7||
       (a.Tag=="SEC"?min.Y<=center.Y:max.Y>=center.Y))
       throw new InvalidDataException("Invalid slot/alignment "+a.Tag+" at "+a.AlignmentPoint+" expected "+slot+" bounds "+min+" / "+max+" justify "+a.Justify+" rotation "+a.Rotation);
    double corner=Math.Sqrt(Math.Pow(Math.Max(Math.Abs(min.X-center.X),Math.Abs(max.X-center.X)),2)+Math.Pow(Math.Max(Math.Abs(min.Y-center.Y),Math.Abs(max.Y-center.Y)),2));
    if(corner>r*.97)throw new InvalidDataException("Label too wide/tall for section head: "+a.Tag+" "+corner+" / "+r);
    result.Add(new {tag=a.Tag,text=a.TextString,height=a.Height,rotation=a.Rotation,anchor=new[]{slot.X,slot.Y},bounds=new[]{min.X,min.Y,max.X,max.Y},clearance=r-corner});
  }
  return new {center=new[]{center.X,center.Y},radius=r,labels=result};
 }
}
