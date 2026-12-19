using System.Text.Json;
public static class QueryFixture {
 public static string Layers(string json) {
  using var doc=JsonDocument.Parse(json);
  var query=new LayerQuery(doc.RootElement);
  return JsonSerializer.Serialize(query.Collect(new LayerQuery.Row[]{
    new("1","0",true,true,false,false,true,7,"Continuous",-3,false,query.Viewport!=null?false:null),
    new("2","A-WALL",false,true,false,true,true,3,"Continuous",25,false,query.Viewport!=null?true:null),
    new("3","A-DEF",false,false,true,false,false,4,"Hidden",18,false,query.Viewport!=null?false:null)
  }));
 }
 public static string Run(string json) {
  using var doc=JsonDocument.Parse(json);
  var query=new EntityQuery(doc.RootElement);
  var data=new EntityQuery.Row[]{
   new("A","AcDbLine","A-Wall",new double[]{0,0,10,10},length:12),
   new("B","AcDbCircle","A-WALL",new double[]{10,10,15,15},area:20),
   new("C","AcDbText","A-Note",new double[]{20,20,30,30},"Room 12"),
   new("D","AcDbText","B-Note",null,"Room 13")};
  return JsonSerializer.Serialize(query.Collect(query.Space,data));
 }
}
