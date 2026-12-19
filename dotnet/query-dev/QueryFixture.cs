using System.Text.Json;
public static class QueryFixture {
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
