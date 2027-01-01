using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
int count=0;
void Check(bool ok,string name){
    if(!ok)throw new Exception(name);
    Console.WriteLine($"PASS {++count} {name}");
}
var clips=new List<Clip>();
Core.Add(clips,new("a","文字","示例测试","Code",DateTime.Now,true));
for(int i=0;i<502;i++)Core.Add(clips,new(i.ToString(),"链接","url","Edge",DateTime.Now));
Check(clips.Count==501&&clips[^1].Pin&&clips[^2].Id=="2","500 + favorites");
Core.Add(clips,clips[^1] with {Pin=false});
Check(clips.Count==501&&clips[0].Pin,"deduplicate, preserve pin");
Check(Core.Search(clips,"收藏","code 测试").Single().Id=="a","multi-term and source");
Check(!Core.Search(clips,"链接","Code").Any(),"category");
var j=new JsonObject{["type"]="agent-turn-complete",["last-assistant-message"]="private",["thread-id"]="secret",["turn-id"]="1",["cwd"]=@"C:\work\demo"};
Notice? Codex()=>Core.Parse("codex",j.ToJsonString());
var n=Codex()!;
Check(n.Key!=null&&Codex()!.Key==n.Key&&n.Detail.StartsWith("demo")&&!n.ToString().Contains("private")&&!n.ToString().Contains("secret"),"stable key, no reply or raw session");
j["turn-id"]="2";Check(Codex()!.Key!=n.Key,"different turns");
var viaHook=new JsonObject{["hook_event_name"]="Stop",["session_id"]="secret",["turn_id"]="2",["last_assistant_message"]="private",["cwd"]=@"C:\work\demo"};
Check(Core.Parse("codex-stop",viaHook.ToJsonString()) is {Codex:true} h&&h.Key==Codex()!.Key,"Codex hook and notify count as one");
j["phase"]="commentary";Check(Codex()==null,"intermediate");
j["phase"]="final_answer";j["status"]="failed";Check(Codex()==null,"failed");
j.Remove("status");j["last-assistant-message"]=" ";Check(Codex()==null,"empty");
foreach(var type in new[]{"permission_prompt","agent_needs_input","idle_prompt"}){
    j["notification_type"]=type;
    Check((Core.Parse("claude-notification",j.ToJsonString())?.Urgent==true)==(type!="idle_prompt"),type);
}
j=new JsonObject{["hook_event_name"]="Stop",["last_assistant_message"]="ok",["session_id"]="abc"};
Notice? Claude()=>Core.Parse("claude-stop",j.ToJsonString());
Check(Claude()==null,"no registry or transcript");
j["background_tasks"]=new JsonArray();Check(Claude()!=null,"main reply");
j["agent_id"]="agent";Check(Claude()==null,"subagent");j.Remove("agent_id");
j["session_crons"]=new JsonArray("timer");Check(Claude()==null,"cron");j.Remove("session_crons");
j["background_tasks"]=new JsonArray("task");Check(Claude()==null,"background");
Notice? Asked(string text){j["last_assistant_message"]=text;return Claude();}
j["transcript_path"]=@"C:\none.jsonl";
Check(Asked("都好了。\n\n要我现在换上吗？\n") is {Wait:@"C:\none.jsonl",Urgent:false} asked&&asked.Title=="Claude 在等你回答","background task but asking the user");
Check(Asked("要换吗？\n我先继续跑。")==null&&Asked("见 https://x.com/a?b=1 和 `a?b`")==null,"background progress report is not a question");
j["background_tasks"]=new JsonArray();Check(Asked("要换吗？") is {Wait:null,Title:"Claude 已回复"},"question without background task alerts at once");
j["last_assistant_message"]="ok";j.Remove("transcript_path");j.Remove("background_tasks");
var home=Directory.CreateTempSubdirectory();
try{
    string file=Path.Combine(home.FullName,"test.jsonl");
    j["transcript_path"]=file;
    File.WriteAllText(file,"""{"type":"user","toolUseResult":{"backgroundTaskId":"t"}}""");
    Check(Claude()==null,"pending transcript");
    File.AppendAllText(file,"\n"+"""{"type":"user","message":{"content":"<task-notification><task-id>t</task-id><status>completed</status>"}}"""+"\n"+"""{"type":"assistant","message":{"content":[{"text":"ok"}],"id":"m"}}""");
    Check(Claude()?.Key!=null,"completed transcript with id");
    Check(Claude()!.Detail.Contains('#'),"no title yet falls back to folder and number");
    File.AppendAllText(file,"\n"+"""{"type":"ai-title","aiTitle":"旧标题"}"""+"\n"+"""{"type":"ai-title","aiTitle":" 自动\n标题 "}""");
    Check(Claude()?.Detail=="自动 标题","alert shows the latest generated title on one line");
    j["notification_type"]="permission_prompt";
    Check(Core.Parse("claude-notification",j.ToJsonString())?.Detail=="自动 标题","permission alert shows the title too");j.Remove("notification_type");
    File.AppendAllText(file,"\n"+"""{"type":"custom-title","customTitle":"我改的名字"}"""+"\n"+"""{"type":"ai-title","aiTitle":"自动标题"}""");
    Check(Claude()?.Detail=="我改的名字","renamed conversation keeps the user's name");
    Check(Conversations.Clean(" \t\n")==null&&Conversations.Clean(string.Concat(Enumerable.Repeat("😀",100)))==string.Concat(Enumerable.Repeat("😀",80)),"long titles are cut without breaking characters");
    var codexHome=Environment.GetEnvironmentVariable("CODEX_HOME");
    try{
        Environment.SetEnvironmentVariable("CODEX_HOME",home.FullName);
        Check(Core.Parse("codex-stop",viaHook.ToJsonString())!.Detail.StartsWith("demo"),"Codex without an index falls back");
        File.WriteAllText(Path.Combine(home.FullName,"session_index.jsonl"),"""{"id":"secret","thread_name":"第一版"}"""+"\n"+"""{"id":"other","thread_name":"提到 secret 的别的对话"}"""+"\n"+"""{"id":"secret","thread_name":"第二版"}"""+"\n"+"""{"id":"secret","thr""");
        Check(Core.Parse("codex-stop",viaHook.ToJsonString())!.Detail=="第二版","Codex title comes from its index, last one wins");
    }finally{Environment.SetEnvironmentVariable("CODEX_HOME",codexHome);}
    var quiet=Path.Combine(home.FullName,"quiet.jsonl");var since=DateTime.Now;
    string Row(string type,double seconds)=>new JsonObject{["type"]=type,["timestamp"]=since.ToUniversalTime().AddSeconds(seconds).ToString("yyyy-MM-ddTHH:mm:ss.fffZ")}.ToJsonString()+"\n";
    Check(!Core.Quiet(quiet,since),"unreadable transcript is not quiet");
    File.WriteAllText(quiet,Row("assistant",-2)+Row("system",30));Check(Core.Quiet(quiet,since),"nothing new since Claude asked");
    File.AppendAllText(quiet,Row("user",40));Check(!Core.Quiet(quiet,since),"activity since Claude asked");
    var exe=@"C:\My Apps\Couchpad.exe";
    var settings=Path.Combine(home.FullName,".claude","settings.json");
    Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
    File.WriteAllText(settings,"""{"theme":"dark","hooks":{"Stop":[{"hooks":[{"command":"external"}]}]}}""");
    foreach(bool claude in new[]{true,false}){
        Core.Install(home.FullName,exe,claude);
        Check(Core.Install(home.FullName,exe,claude).Contains("已配置"),"repeat install "+claude);
    }
    var root=JsonNode.Parse(File.ReadAllText(settings))!;
    Check(root["theme"]!.ToString()=="dark"&&root["hooks"]!["Stop"]!.AsArray().Count==2,"preserve other hooks");
    Check(Directory.GetFiles(Path.GetDirectoryName(settings)!,"*.bak").Length==1,"backup");
    // 从旧版（一行命令）升级
    var moved=@"D:\新 目录\100% $a\Mote.exe";
    var toml=Path.Combine(home.FullName,".codex","config.toml");
    var legacy=new JsonObject{["theme"]="dark",["hooks"]=new JsonObject{
        ["Stop"]=new JsonArray(new JsonObject{["hooks"]=new JsonArray(new JsonObject{["type"]="command",["command"]="external"})},new JsonObject{["hooks"]=new JsonArray(new JsonObject{["type"]="command",["command"]="\"C:/旧/Couchpad.exe\" --notify claude-stop",["timeout"]=10})}),
        ["Notification"]=new JsonArray(new JsonObject{["hooks"]=new JsonArray(new JsonObject{["type"]="command",["command"]="\"C:/旧/Couchpad.exe\" --notify claude-notification"})})}};
    File.WriteAllText(settings,legacy.ToJsonString());
    File.WriteAllText(toml,"notify = [\"C:/Old/Couchpad.exe\", \"--notify\", \"codex\"]\nmodel = \"x\"\n");
    Check(Core.Installed(home.FullName,moved,true) is {Current:false,Path:"C:/旧/Couchpad.exe"}&&Core.Installed(home.FullName,moved,false) is {Current:false},"detect Couchpad hooks");
    Check(Core.Repair(home.FullName,moved).SequenceEqual(["Claude Code","Codex"]),"repair on start");
    root=JsonNode.Parse(File.ReadAllText(settings))!;
    var stop=root["hooks"]!["Stop"]!.AsArray();var hook=stop[1]!["hooks"]![0]!;
    Check(stop.Count==2&&stop[0]!["hooks"]![0]!["command"]!.ToString()=="external"&&root["theme"]!.ToString()=="dark"&&hook["command"]!.ToString()==moved&&hook["args"]!.ToJsonString()=="[\"--notify\",\"claude-stop\"]"&&!root.ToJsonString().Contains("Couchpad"),"hooks start Mote directly");
    var text2=File.ReadAllText(toml);
    Check(!text2.Contains("Couchpad")&&text2.Split("notify =").Length==2&&text2.Contains("model = \"x\""),"Codex notify moves to Mote");
    Check(Core.Repair(home.FullName,moved).Count==0,"repair only once");
    File.WriteAllText(settings,legacy.ToJsonString().Replace("C:/旧/Couchpad.exe",moved.Replace("\\","/")));
    Check(Core.Repair(home.FullName,moved).SequenceEqual(["Claude Code"]),"4.0 command line format is upgraded");
    File.WriteAllText(settings,"""{"hooks":{"Stop":[{"hooks":[{"type":"command","command":"C:/x/Remote.exe","args":["--notify","claude-stop"]}]}]}}""");
    File.WriteAllText(toml,"model = \"x\"\n");
    Check(Core.Repair(home.FullName,moved).Count==0&&File.ReadAllText(toml)=="model = \"x\"\n"&&!File.Exists(Path.Combine(home.FullName,".codex","hooks.json")),"never installs by itself");
    File.WriteAllText(settings,"{broken");Check(Core.Repair(home.FullName,moved).Count==0&&File.ReadAllText(settings)=="{broken","leave broken settings alone");
    var config=Path.Combine(home.FullName,".codex","config.toml");
    File.WriteAllText(config,"notify = [\"other\"]");
    Core.Install(home.FullName,exe,false);
    Check(File.ReadAllText(config)=="notify = [\"other\"]","preserve notify");
    // notify 被占用时改用钩子
    var hooks=Path.Combine(home.FullName,".codex","hooks.json");
    string Hook(int i)=>JsonNode.Parse(File.ReadAllText(hooks))!["hooks"]!["Stop"]![i]!["hooks"]![0]!["command"]!.ToString();
    Check(Hook(0)==@"& 'C:\My Apps\Couchpad.exe' --notify codex-stop"&&Core.Installed(home.FullName,exe,false) is {Current:true},"Codex hook when notify is taken");
    Check(Core.Install(home.FullName,exe,false).Contains("已配置"),"repeat Codex hook");
    File.WriteAllText(hooks,"""{"description":"mine","hooks":{"Stop":[{"hooks":[{"type":"command","command":"external"}]},{"hooks":[{"type":"command","command":"& 'C:/旧/Mote.exe' --notify codex-stop"}]}]}}""");
    var quoted=@"D:\it's 新\$a\Mote.exe";
    Check(Core.Repair(home.FullName,quoted).Contains("Codex")&&Hook(0)=="external"&&Hook(1)==@"& 'D:\it''s 新\$a\Mote.exe' --notify codex-stop"&&Core.Installed(home.FullName,quoted,false) is {Current:true}&&JsonNode.Parse(File.ReadAllText(hooks))!["description"]!.ToString()=="mine","Codex hook follows the program, others kept");
    File.WriteAllText(hooks,"""{"hooks":{"Stop":[{"hooks":[{"type":"command","command":"& 'C:/x/Remote.exe' --notify codex-stop"}]}]}}""");
    Check(Core.Installed(home.FullName,exe,false)==null&&!Core.Repair(home.FullName,exe).Contains("Codex"),"similar Codex hook untouched");
    File.Delete(hooks);
    const string similar="notify = [\"C:/x/Remote.exe\", \"--notify\", \"codex\"]";
    File.WriteAllText(config,similar);Core.Install(home.FullName,exe,false);
    Check(File.ReadAllText(config)==similar,"similar program name untouched");
}finally{home.Delete(true);}
var queue=new List<Notice>{n};
var recent=new Queue<string>();
Check(!queue.Remember(n.Key!,recent),"deduplicate restored queue");
Check(queue.Remember("new",recent)&&!queue.Remember("new",recent),"recent reply dedup");
for(int i=0;i<128;i++)queue.Remember(i.ToString(),recent);
Check(recent.Count==128&&!recent.Contains("new"),"bounded dedup");
queue.ReplaceHidden(true);
var newer=n with{Key="next",Time=n.Time.AddMinutes(1)};
queue.Insert(0,newer);
Check(!queue[0].Hidden&&queue[1].Hidden,"preserve stowed alerts");
queue.RemoveAt(1);
queue.Restore([n,newer]);
Check(queue.Count==2&&queue[0]==newer&&queue[1]==n,"undo retains newer arrivals");
queue.Restore([n with{Key=null,Urgent=true},n with{Key=null,Urgent=true}]);
Check(queue.Count==4,"permission requests remain separate");

var tools=new ToolOptions{Ignore="Demo.exe，Other",Key="sample:fx",AppId="app",ApiKey="key",Secret="test"};
Check(tools.Excluded("demo")&&tools.Excluded("OTHER")&&tools.Excluded("KeePassXC")&&!tools.Excluded("Demo2"),"shared exclusions");
Check(Services.Merge("中文\n 识别\r\nHello\nworld\n!\nword-\nbreak")=="中文识别Hello world! word-break","merge OCR lines");
using(var req=Services.Translation("a+b & 中文",tools with{Engine="Google",Language="ZH-HANT"}))
    Check(req.RequestUri!.Query.Contains("a%2Bb%20%26")&&req.RequestUri.Query.Contains("tl=zh-TW"),"Google encoding");
Check(Services.Decode("Google","""[[["第1行\n"],["第2行"],[null]], [[ "名词",["苹果","苹果树"]]]]""")=="第1行\n第2行\n名词  苹果、苹果树","Google paragraphs and dictionary");
try{Services.Translation(new string('x',5001),tools with{Engine="Google"});Check(false,"limit");}catch(InvalidOperationException){Check(true,"Google text limit");}
using(var req=Services.Translation("a+b",tools with{Engine="DeepL"}))
    Check(req.RequestUri!.Host=="api-free.deepl.com"&&req.Headers.Authorization?.Parameter=="sample:fx"&&JsonNode.Parse(await req.Content!.ReadAsStringAsync())?["text"]?[0]?.ToString()=="a+b","DeepL free request");
using(var req=Services.Translation("a+b",tools with{Engine="DeepL",Key="pro"}))
    Check(req.RequestUri!.Host=="api.deepl.com","DeepL pro");
Check(Services.Decode("DeepL","""{"translations":[{"text":"译文"}]}""")=="译文","DeepL response");
using(var req=Services.Translation("a+b",tools))
    Check(req.RequestUri!.Host=="translate.google.com" && req.RequestUri.Scheme=="https","default translation provider");
var upgraded=System.Text.Json.JsonSerializer.Deserialize<ToolOptions>("""{"Engine":"retired","Language":"EN-US","AppId":"app","ApiKey":"key","Secret":"secret","Selection":true}""")!;
Check(upgraded.Engine=="Google" && upgraded.Language=="EN-US" && upgraded.Selection && upgraded.AppId=="app" && upgraded.ApiKey=="key" && upgraded.Secret=="secret","retired provider migration preserves preferences");
Check(System.Text.Json.JsonSerializer.Deserialize<ToolOptions>("""{"Engine":"DeepL","Key":"test"}""") is {Engine:"DeepL",Key:"test"},"keep existing DeepL configuration");
foreach(var engine in ToolOptions.Engines)
    Check(System.Text.Json.JsonSerializer.Deserialize<ToolOptions>(System.Text.Json.JsonSerializer.Serialize(new ToolOptions{Engine=engine}))!.Engine==engine,"engine "+engine);
Check(Services.Failure("DeepL",456).Contains("额度")&&Services.Failure("Google",429).Contains("429")&&Services.Failure("讯飞",500).Contains("500"),"service errors");

using(var req=Services.Formula([1,2,3],tools,DateTimeOffset.UnixEpoch))
{
    var bytes=await req.Content!.ReadAsByteArrayAsync();
    var digest="SHA-256="+Convert.ToBase64String(System.Security.Cryptography.SHA256.HashData(bytes));
    var canonical="host: rest-api.xfyun.cn\ndate: Thu, 01 Jan 1970 00:00:00 GMT\nPOST /v2/itr HTTP/1.1\ndigest: "+digest;
    var signature=Convert.ToBase64String(System.Security.Cryptography.HMACSHA256.HashData("test"u8,System.Text.Encoding.UTF8.GetBytes(canonical)));
    Check(req.Headers.GetValues("Digest").Single()==digest&&req.Headers.GetValues("Authorization").Single().Contains(signature)&&
        JsonNode.Parse(bytes)?["data"]?["image"]?.ToString()=="AQID","formula signature and body");
}
Check(Services.Decode("讯飞","""{"code":0,"data":{"region":[{"recog":{"content":"ifly-latex-begin x^2 ifly-latex-end"}},{"recog":{"content":"y"}}]}}""")=="x^2\ny","LaTeX extraction");
try{Services.Decode("讯飞","""{"code":"10313","message":"sensitive"}""");Check(false,"error");}catch(InvalidDataException e){Check(!e.Message.Contains("sensitive")&&e.Message.Contains("10313"),"formula errors sanitized");}
var code=Directory.CreateTempSubdirectory();
try
{
    var keys=Path.Combine(code.FullName,"keybindings.json");
    Check(JumpKey.Install(Path.Combine(code.FullName,"none","keybindings.json")).Contains("未改动"),"no VS Code folder");
    Check(!JumpKey.Installed(keys)&&JumpKey.Install(keys).Contains("已写入")&&JumpKey.Installed(keys)&&JumpKey.Install(keys).Contains("已配置"),"jump key in a new file");
    foreach(var body in new[]{"// 说明 [a]\n[\n]","/* [ */ [\r\n  { \"key\": \"ctrl+k\", \"command\": \"x\" }, // 注释\r\n]\r\n"," [{\"key\":\"ctrl+f19\",\"command\":\"other\"}]"})
    {
        File.WriteAllText(keys,body);
        Check(JumpKey.Install(keys).Contains("已写入")&&JumpKey.Installed(keys),"jump key added");
        var lines=File.ReadAllText(keys);
        int from=lines.IndexOf("\n    { \"key\": \"ctrl+f19\", \"command\": \"claude"),to=lines.IndexOf('}',from)+1;
        if(lines[to]==',')to++;
        Check(lines.Remove(from,to-from)==body,"existing keys and comments kept");
    }
    foreach(var body in new[]{"{broken","{\"a\":[1]}"}){File.WriteAllText(keys,body);Check(JumpKey.Install(keys).Contains("未改动")&&File.ReadAllText(keys)==body,"leave unusual keybindings alone");}
}
finally{code.Delete(true);}
var tmp=Directory.CreateTempSubdirectory();
try
{
    var id=Guid.NewGuid().ToString("D");
    var path=Path.Combine(tmp.FullName,"rollout-2026-12-15-"+id+".jsonl");
    var header="""{"type":"session_meta","payload":{"source":"vscode","thread_source":"user","id":"ID"}}""".Replace("ID",id);
    var reply="""{"type":"response_item","payload":{"type":"message","role":"assistant","phase":"final_answer","content":[{"type":"output_text","text":"done"}]}}""";
    var complete="""{"type":"event_msg","payload":{"type":"task_complete","turn_id":"2","last_agent_message":"done"}}""";
    void Write(params string[] lines)=>File.WriteAllLines(path,lines);
    bool Ready()=>Conversations.Complete(path,id,"2");
    Write(header,reply,complete);
    Check(Ready()&&!Conversations.Complete(path,id,"1"),"only latest confirmed turn");
    Write(header,reply);Check(!Ready()&&Conversations.UserThread(path,id),"Codex hook runs before the completion record");
    Write(header,reply,complete);
    Check(Conversations.Find(tmp.FullName,true,Conversations.Identity(true,id)!)?.Id==id&&Conversations.Find(tmp.FullName,false,Conversations.Identity(false,id)!)==null,"resolve provider and digest");
    // 会话目录放在其他盘，原位置只留联接
    if(OperatingSystem.IsWindows())
    {
        var real=Directory.CreateDirectory(Path.Combine(tmp.FullName,"real"));
        var projects=Directory.CreateDirectory(Path.Combine(tmp.FullName,"projects")).FullName;
        var link=Path.Combine(projects,Regex.Replace(real.FullName,"[^a-zA-Z0-9]","-"));
        using(var mk=System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe",["/c","mklink","/J",link,real.FullName]){RedirectStandardOutput=true})!)mk.WaitForExit();
        void Session(string cwd)=>File.WriteAllLines(Path.Combine(real.FullName,id+".jsonl"),["{\"type\":\"summary\"}",new JsonObject{["type"]="user",["cwd"]=cwd}.ToJsonString()]);
        Session(real.FullName);
        var hit=Conversations.Find(projects,false,Conversations.Identity(false,id)!);
        Check(hit?.Id==id,"find session through a junction");
        Check(Conversations.Folder(hit!.Value.Path)==real.FullName,"session folder");
        Session(tmp.FullName);Check(Conversations.Folder(hit.Value.Path)==null,"merged session keeps the current window");
        Directory.Delete(link);
        // 点开对话时用哪个 VS Code 窗口
        var ide=Directory.CreateDirectory(Path.Combine(tmp.FullName,"ide")).FullName;
        void Window(int port,string app,params string[] folders)=>File.WriteAllText(Path.Combine(ide,port+".lock"),new JsonObject{["workspaceFolders"]=new JsonArray(folders.Select(f=>(JsonNode)f).ToArray()),["ideName"]=app}.ToJsonString());
        Window(1,"Visual Studio Code");Window(2,"Visual Studio Code",@"c:\Work\app",@"c:\Work\lib");Window(3,"Visual Studio Code",@"c:\Old");Window(4,"PyCharm",@"c:\Users\me");File.WriteAllText(Path.Combine(ide,"5.lock"),"{");
        Check(Conversations.Windows(ide,[1,2,4,5]).SequenceEqual([null,@"c:\Work\app"])&&Conversations.Windows(Path.Combine(ide,"none"),[1]).Count==0,"open VS Code windows only");
        Conversations.Route Go(string folder,params string?[] windows)=>Conversations.Choose(folder,@"C:\Users\me",windows);
        Check(Go(@"C:\Users\me",[null])==Conversations.Route.Stay,"window without a folder opens home sessions");
        Check(Go(@"C:\Users\me",null,@"c:\users\me\")==Conversations.Route.Stay,"every window can open it");
        Check(Go(@"C:\Users\me",@"c:\Work\app",null)==Conversations.Route.Bare,"switch to the window without a folder");
        Check(Go(@"C:\Work\app",@"c:\Work\app",null)==Conversations.Route.Folder&&Go(@"C:\Users\me",@"c:\Work\app",@"c:\Users\me",null)==Conversations.Route.Folder,"switch to the folder window");
        Check(Go(@"C:\Work\app",[null])==Conversations.Route.Folder,"no window can open it");
        Check(Conversations.Bare("修 app 的 bug - Visual Studio Code",[@"c:\Work\app",null])&&!Conversations.Bare("修 bug - app - Visual Studio Code",[@"c:\Work\app",null]),"tell windows apart by title");
    }
    Write(header,reply.Replace("done","other"),complete);Check(!Ready(),"mismatched reply");
    Write(header.Replace("user","subagent"),reply,complete);Check(!Ready()&&!Conversations.UserThread(path,id),"ignore background thread");
    Write(header,reply,complete,"""{"type":"event_msg","payload":{"type":"user_message"}}""");Check(!Ready(),"new user turn");
    Write(header,reply.Replace("final_answer","commentary"),complete);Check(!Ready(),"commentary cannot finish");
    Write(header,reply,complete,"{");Check(!Ready(),"partial write");
    j["transcript_path"]=path;
    var task="""{"type":"user","toolUseResult":{"backgroundTaskId":"t"}}""";
    foreach(var end in new[]{"<status>killed</status>","[Monitor expired after 30s]"})
    {
        Write(task,"""{"type":"user","message":{"content":[{"type":"text","text":"<task-notification><task-id>t</task-id>END"}]}}""".Replace("END",end));
        Check(Claude()!=null,"Claude "+end);
    }
    Write(task,"""{"type":"user","message":{"content":[{"type":"text","text":"new prompt"}]}}""");
    Check(Claude()!=null,"VS Code prompt ends history scan");
}
finally{tmp.Delete(true);}

foreach(var dpi in new[]{96,120,144,168,192,240,288})
{
    bool valid=true;
    foreach(var width in new[]{360,395,460,499,500,649,650,760,900,1280})
    foreach(var height in new[]{250,272,360,470,600})
    foreach(var preview in new[]{true,false})
    {
        var l=new ResultLayout(width,height,preview);
        var parts=new List<System.Drawing.Rectangle>{l.Source,l.Translation,l.Original,l.Pin,l.More,l.Engine,l.Translate,l.Copy,l.Status};
        if(!l.Compact)parts.Add(l.Formula);
        parts.Add(l.Language);
        if(preview)parts.Add(l.Image);
        if(!preview||l.Split)parts.Add(l.Body);
        int Px(int v)=>(int)Math.Round(v*dpi/96.0);
        var rects=parts.Select(r=>System.Drawing.Rectangle.FromLTRB(Px(r.Left),Px(r.Top),Px(r.Right),Px(r.Bottom))).ToList();
        valid &= l.Body.Width>=330 && l.Body.Height>=118 && rects.All(r=>r.Left>=0 && r.Top>=0 && r.Right<=Px(width)&&r.Bottom<=Px(height));
        valid &= rects.Select((a,i)=>!rects.Skip(i+1).Any(b=>a.IntersectsWith(b))).All(v=>v);
    }
    Check(valid,$"OCR geometry {dpi*100/96}%");
}

foreach(int dpi in new[]{96,120,144,168,192,240,288})
{
    int Px(int x)=>(int)Math.Round(x*dpi/96.0);
    void Verify(int width,int height,List<System.Drawing.Rectangle> boxes)
    {
        var rects=boxes.Select(b=>System.Drawing.Rectangle.FromLTRB(Px(b.Left),Px(b.Top),Px(b.Right),Px(b.Bottom))).ToList();
        foreach(var (b,i) in rects.Select((b,i)=>(b,i)))
            if(b.Width<=0||b.Height<=0||b.Left<0||b.Top<0||b.Right>Px(width)||b.Bottom>Px(height)||rects.Skip(i+1).Any(c=>c.IntersectsWith(b)))
                throw new Exception($"Layout collision at {dpi} dpi {width}x{height} {b}");
    }
    foreach(int width in new[]{360,395,436,500,530,700})
    foreach(int height in new[]{400,420,456,520,640})
    {
        var l=new SettingsLayout(width,height);
        List<System.Drawing.Rectangle> rects=[l.Save,l.Cancel,l.Note];
        for(int i=0;i<3;i++)rects.Add(l.Tab(i));
        for(int i=0;i<SettingsLayout.Rows;i++)
        {
            rects.Add(l.Label(i));rects.Add(l.Field(i));
            if(!l.Sheet.Contains(l.Field(i))||!l.Sheet.Contains(l.Label(i))||l.Field(i).Width<180)throw new Exception("Settings field outside sheet");
        }
        Verify(width,height,rects);
    }
    Check(true,$"Settings at {dpi*100/96}%");
    foreach(int width in new[]{360,384,455,523,524,600,699,700,800,932,1280})
    foreach(int height in new[]{250,320,420,510,700,1080})
    {
        var l=new BrowserLayout(width,height);
        if(l.W>width||l.H>height)throw new Exception("Panel exceeds workspace");
        List<System.Drawing.Rectangle> rects=[l.Search,l.Close,l.List,l.Paste,l.Copy,l.Plain,new(10,l.H-50,80,36),new(90,l.H-50,48,36)];
        for(int i=0;i<6;i++)rects.Add(l.Tab(i));
        if(l.Narrow)rects.Add(l.Toggle);else rects.Add(l.Preview);
        Verify(l.W,l.H,rects);
        if(l.Narrow){rects.Remove(l.List);rects.Add(l.Preview);Verify(l.W,l.H,rects);}
        var a=new NoticeLayout(width,height,true,true);
        if(a.H>height||a.W>width)throw new Exception("Alert exceeds workspace");
        Verify(a.W,a.H,[a.Inbox,a.Jump,a.Refresh,new(a.W-98,80,86,32),new(10,80,154,32),new(a.W-84,12,34,34),new(a.W-46,12,34,34)]);
    }
    Check(true,$"History, prompts and alerts at {dpi*100/96}%");
}
