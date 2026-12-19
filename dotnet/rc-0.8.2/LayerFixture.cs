using System.Text.Json;
using System.Linq;
public static class LayerFixture {
    public static string Apply(string json,bool current,bool dependent){
        using var doc=JsonDocument.Parse(json);
        var edit=new LayerEdit(doc.RootElement);
        edit.Guard(current,dependent);
        if(edit.Freeze is bool freeze){
            var old=freeze?new[]{"1","3"}:new[]{"1","2","3"};
            return JsonSerializer.Serialize(new {ids=LayerEdit.SetFrozen(old,"2",freeze)});
        }
        var state=new LayerEdit.State(true,false,false,true,1,"RGB:1,2,3","Hidden",-3);
        return JsonSerializer.Serialize(edit.Expected(state,"Continuous"));
    }
    public static bool Idempotent(){
        var original=new[]{"1","3"};
        return LayerEdit.SetFrozen(original,"1",true).SequenceEqual(original) &&
            LayerEdit.SetFrozen(original,"2",false).SequenceEqual(original);
    }
}
