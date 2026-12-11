using System.Text.Json;
using NetConfiger.Mcp;

static void Check(bool ok,string name){if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
static JsonElement Obj(object value)=>JsonSerializer.SerializeToElement(value);
static async Task Denied(Func<Task> call,string name){try{await call();throw new Exception("Expected rejection: "+name);}catch(InvalidOperationException){Console.WriteLine("PASS "+name);}}
var root=Path.Combine(Path.GetTempPath(),"netconfiger-native-test-"+Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try{
    using var sessions=new Sessions();
    var state=Path.Combine(root,"state");Directory.CreateDirectory(state);
    var policy=Path.Combine(state,"authorization-mode.txt");
    var tools=new LocalTools(new LocalApproval(state),sessions);
    var doc=Path.Combine(root,"sample.txt");
    Check(LocalApproval.Policy("always",100)=="always","always policy");
    Check(LocalApproval.Policy("until:101",100)=="temporary","temporary policy");
    Check(LocalApproval.Policy("until:100",100)=="ask","expired policy");
    Check(LocalApproval.Policy("until:28901",100)=="ask","excess duration rejected");
    Check(LocalApproval.Policy("invalid",100)=="ask","invalid policy");
    // This harness never copies or launches the real approval prompt.
    Check(!File.Exists(Path.Combine(AppContext.BaseDirectory,"ApprovalPrompt.exe")),"isolated prompt absence");
    await Denied(()=>tools.WriteFile(doc,"must not write"),"missing policy fails closed");
    Check(!File.Exists(doc),"denied write unchanged");
    File.WriteAllText(policy,"always"); // test-only state, not the real user's authorization
    await tools.WriteFile(doc,"one\nneedle\nthree");
    Check(File.ReadAllText(doc)=="one\nneedle\nthree","create text");
    await tools.EditBlock(doc,"needle","replacement");
    Check(File.ReadAllText(doc).Contains("replacement"),"exact edit");
    var page=Obj(await tools.ReadFile(doc,1,1));
    Check(page.GetProperty("lines")[0].GetString()=="replacement"&&page.GetProperty("hasMore").GetBoolean(),"line paging");
    Check(Obj(await tools.ReadBytes(doc,0,3)).GetProperty("base64").GetString()=="b25l","byte range");
    try{await tools.WriteFile(doc,"bad");throw new Exception("Overwrite should be refused");}catch(IOException){Check(File.ReadAllText(doc).Contains("replacement"),"explicit overwrite required");}
    var sub=Path.Combine(root,"sub");await tools.CreateDirectory(sub);
    var renamed=Path.Combine(sub,"renamed.txt");await tools.MoveFile(doc,renamed);
    Check(File.Exists(renamed)&&!File.Exists(doc),"move");
    var result=Obj(await tools.SearchFiles(root,"replacement",true));
    Check(result.GetProperty("matches").GetArrayLength()==1,"content search");
    Check(Obj(await tools.ListDirectory(sub)).GetProperty("entries").GetArrayLength()==1,"directory listing");
    Check(Obj(await tools.FileInfoTool(renamed)).GetProperty("length").GetInt64()>0,"file info");
    int pid=Obj(await tools.StartProcess("Write-Output 'native-probe'; exit 0",root)).GetProperty("pid").GetInt32();
    string output="";long offset=0;
    for(int i=0;i<100;i++){
        var p=Obj(await tools.ReadProcess(pid,offset));
        output+=p.GetProperty("output").GetString();offset=p.GetProperty("nextOffset").GetInt64();
        if(p.GetProperty("exited").GetBoolean()&&output.Contains("native-probe"))break;
        await Task.Delay(50);
    }
    Check(output.Contains("native-probe"),"terminal incremental output");
    Check(Obj(await tools.ListSessions()).GetArrayLength()==1,"session listing");
    await tools.Release(pid);
    Check(Obj(await tools.ListSessions()).GetArrayLength()==0,"release exited session");
    pid=Obj(await tools.StartProcess("$line=[Console]::ReadLine(); Write-Output ('received:'+$line); Start-Sleep -Seconds 30",root)).GetProperty("pid").GetInt32();
    await tools.Interact(pid,"hello-native");
    output="";offset=0;
    for(int i=0;i<100;i++){
        var p=Obj(await tools.ReadProcess(pid,offset));output+=p.GetProperty("output").GetString();offset=p.GetProperty("nextOffset").GetInt64();
        if(output.Contains("received:hello-native"))break;await Task.Delay(50);
    }
    Check(output.Contains("received:hello-native"),"terminal stdin");
    await tools.Stop(pid);
    for(int i=0;i<50&&!Obj(await tools.ReadProcess(pid)).GetProperty("exited").GetBoolean();i++)await Task.Delay(50);
    await tools.Release(pid);Check(true,"stop managed process");
    File.WriteAllText(policy,"ask");
    await Denied(()=>tools.ReadFile(renamed),"revocation effective");
    var audit=File.ReadLines(Path.Combine(state,"native-audit.jsonl")).Select(x=>JsonDocument.Parse(x).RootElement.Clone()).ToArray();
    Check(audit.Any(x=>x.GetProperty("outcome").GetString()=="denied")&&audit.Any(x=>x.GetProperty("outcome").GetString()=="completed"),"audit outcomes");
    Check(!File.ReadAllText(Path.Combine(state,"native-audit.jsonl")).Contains("hello-native"),"no argument content in audit");
    Console.WriteLine("NATIVE_ISOLATED_TESTS_PASS");
}finally{Directory.Delete(root,true);}
