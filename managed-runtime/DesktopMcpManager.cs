using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows.Forms;
[assembly: System.Reflection.AssemblyTitle("NetConfiger Desktop MCP")]
[assembly: System.Reflection.AssemblyProduct("NetConfiger Desktop MCP")]
[assembly: System.Reflection.AssemblyCompany("NetConfiger")]
[assembly: System.Reflection.AssemblyVersion("1.1.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.1.0.0")]

class DesktopMcpManager : Form {
#if GUI_FIXTURE
 const string TaskName="NetConfiger-GUI-Fixture-v2";
 const int HealthPort=28789;
 const string SupervisorMutex=@"Global\NetConfiger-Supervisor-Fixture-v2";
 const string StopEvent=@"Local\NetConfiger-Supervisor-Fixture-Stop-v2";
#else
 const string TaskName="OpenAI-Local-Desktop-MCP";
 const int HealthPort=18789;
 const string SupervisorMutex=@"Global\OpenAI-Local-Desktop-MCP-Supervisor-v2";
 const string StopEvent=@"Local\NetConfiger-Desktop-MCP-Stop-v2";
#endif
 readonly string root=AppDomain.CurrentDomain.BaseDirectory;
 Label status, detail, schedule, publicIp, remoteStatus, proxy, authStatus;
 Button start, stop, restart, auto, logs, refresh, config, proxyConfig, auth;
 TextBox output;
 Timer timer, ipTimer; bool ipBusy=false;
 bool busy=false, refreshing=false, manualRefreshing=false, autoEnabled=false, pendingConfig=false; string lastAction=""; DateTime lastActionAt=DateTime.MinValue;
 static readonly Color Ink=Color.FromArgb(31,41,55), Muted=Color.FromArgb(100,116,139), Blue=Color.FromArgb(37,99,235);
 static readonly string InstanceName=@"Local\OpenAI-Local-Desktop-MCP-GUI-v2";
 static readonly string WakeName=InstanceName+"-Wake";
 NotifyIcon tray; ToolStripMenuItem trayStart,trayStop,trayRestart; Timer wakeTimer;
 bool exiting=false, taskRunning=false;
 [STAThread] static void Main(){
  bool owner=false;
  using(var mutex=new System.Threading.Mutex(false,InstanceName)){
   try{try{owner=mutex.WaitOne(0);}catch(System.Threading.AbandonedMutexException){owner=true;}
    if(!owner){try{using(var wake=System.Threading.EventWaitHandle.OpenExisting(WakeName)){wake.Set();}}catch(System.Threading.WaitHandleCannotBeOpenedException){}return;}
    using(var wake=new System.Threading.EventWaitHandle(false,System.Threading.EventResetMode.AutoReset,WakeName)){
     Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
     using(var f=new DesktopMcpManager()){f.wakeTimer=new Timer{Interval=250};f.wakeTimer.Tick+=(s,e)=>{if(wake.WaitOne(0))f.ShowManager();};f.wakeTimer.Start();Application.Run(f);}
    }
   }finally{if(owner)mutex.ReleaseMutex();}
  }
 }
 void ShowManager(){if(IsDisposed)return;Show();ShowInTaskbar=true;WindowState=FormWindowState.Normal;Activate();BringToFront();}
 void HideManager(){Hide();ShowInTaskbar=false;}
 Icon brandIcon;
 Icon BrandIcon(){if(brandIcon==null){brandIcon=Icon.ExtractAssociatedIcon(Application.ExecutablePath);}return brandIcon;}
 void OpenWebsite(){try{Process.Start(new ProcessStartInfo("https://netconfiger.com"){UseShellExecute=true});}catch{MessageBox.Show("无法打开官网，请在浏览器访问 https://netconfiger.com");}}
 void SetupTray(){
  var menu=new ContextMenuStrip();
  menu.Items.Add("打开管理界面",null,(s,e)=>ShowManager());
  menu.Items.Add("隧道设置",null,(s,e)=>BeginInvoke(new Action(()=>{ShowManager();ShowTunnelConfig();})));
  menu.Items.Add("代理设置",null,(s,e)=>BeginInvoke(new Action(()=>{ShowManager();ShowConfig();})));
  menu.Items.Add(new ToolStripSeparator());
  trayStart=new ToolStripMenuItem("启动连接");trayStart.Click+=async(s,e)=>await Act("start");
  trayStop=new ToolStripMenuItem("断开连接");trayStop.Click+=async(s,e)=>{if(MessageBox.Show("断开后 ChatGPT 将无法访问本机。确定？","断开连接",MessageBoxButtons.YesNo)==DialogResult.Yes)await Act("stop");};
  trayRestart=new ToolStripMenuItem("重新连接");trayRestart.Click+=async(s,e)=>await Act("restart");
  menu.Items.AddRange(new ToolStripItem[]{trayStart,trayStop,trayRestart});
  menu.Items.Add("访问官网 netconfiger.com",null,(s,e)=>OpenWebsite());
  menu.Items.Add("日志目录",null,(s,e)=>OpenLogs());
  menu.Items.Add(new ToolStripSeparator());
  menu.Items.Add("退出管理界面（保留连接）",null,(s,e)=>{exiting=true;Close();});
  menu.Items.Add("完全退出（断开连接）",null,async(s,e)=>{if(busy){MessageBox.Show(this,"后台操作正在执行，请稍后再退出。");return;}if(MessageBox.Show("停止后台连接并退出？","完全退出",MessageBoxButtons.YesNo)==DialogResult.Yes){await Act("stop");if(!taskRunning&&!busy){exiting=true;Close();}else MessageBox.Show("后台仍在运行，未退出。");}});
    tray=new NotifyIcon{Icon=BrandIcon(),Text="NetConfiger Desktop MCP",ContextMenuStrip=menu,Visible=true};
#if GUI_FIXTURE
  tray.Visible=false;
#endif
  tray.DoubleClick+=(s,e)=>ShowManager();
  Resize+=(s,e)=>{if(WindowState==FormWindowState.Minimized)HideManager();};
  FormClosing+=(s,e)=>{if(!exiting&&e.CloseReason==CloseReason.UserClosing){e.Cancel=true;HideManager();}};
  FormClosed+=(s,e)=>{if(wakeTimer!=null){wakeTimer.Stop();wakeTimer.Dispose();}tray.Visible=false;tray.Dispose();menu.Dispose();};
 }
 static void CommitConfig(string tmp,string path){
  if(!File.Exists(path)){File.Move(tmp,path);return;}
  string backup=path+"."+Guid.NewGuid().ToString("N")+".rollback";
  bool committed=false;try{for(int i=0;;i++){try{File.Replace(tmp,path,backup);committed=true;break;}catch(IOException){if(i>=4)throw;System.Threading.Thread.Sleep(50);}}}
  finally{try{if(committed&&File.Exists(backup))File.Delete(backup);}catch{}}
 }
 static void CheckEncryptedCredential(string encrypted){
  if(string.IsNullOrEmpty(encrypted)||encrypted.Length%2!=0||!Regex.IsMatch(encrypted,"^[0-9a-fA-F]+$"))throw new InvalidDataException("Encrypted credential format");
  byte[] cipher=new byte[encrypted.Length/2];
  for(int i=0;i<cipher.Length;i++)cipher[i]=Convert.ToByte(encrypted.Substring(i*2,2),16);
  byte[] clear=System.Security.Cryptography.ProtectedData.Unprotect(cipher,null,System.Security.Cryptography.DataProtectionScope.CurrentUser);
  try{if(clear.Length==0||clear.Length%2!=0)throw new InvalidDataException("Empty or invalid credential");}
  finally{Array.Clear(clear,0,clear.Length);}
 }
 string ConfigError(Exception ex){
  string code=ex.GetType().Name+" / 0x"+ex.HResult.ToString("X8");
  try{File.AppendAllText(Path.Combine(root,"managed-runtime","gui-config.log"),DateTime.Now.ToString("o")+" config save failed: "+code+Environment.NewLine);}catch{}
  if(ex is UnauthorizedAccessException)return "没有配置文件写入权限。";
  if(ex is System.Security.Cryptography.CryptographicException)return "Windows 凭据加密或解密失败，请确认当前登录的 Windows 用户。";
  if(ex is IOException)return "配置文件无法写入，可能被占用或磁盘空间不足。";
  return "配置保存失败。";
 }
  string TunnelConfigPath(){
#if GUI_FIXTURE
  return Path.Combine(root,"managed-runtime","test-state","tunnel-settings.txt");
#else
  return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OpenAI-Local-Desktop-MCP","tunnel-settings.txt");
#endif
 }
 void ShowTunnelConfig(){if(busy){MessageBox.Show(this,"后台操作正在执行，请稍后再修改连接设置。");return;}try{EnsureTaskMatches();}catch(Exception ex){MessageBox.Show(this,ex.Message,"隧道设置");return;}
  string path=TunnelConfigPath();string[] old;
  try{old=File.Exists(path)?File.ReadAllLines(path):new[]{"",""};if(old.Length!=2){MessageBox.Show(this,"原连接配置格式不正确，请重新填写隧道 ID 和凭据。保存前不会修改原文件。");old=new[]{"",""};}}catch{MessageBox.Show(this,"无法读取隧道配置，请检查安装目录和权限。");return;}
  using(var f=new Form{Text="隧道连接设置",Size=new Size(610,290),StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false}){
   var id=new TextBox{Location=new Point(24,48),Width=540,Text=old[0]};
   var key=new TextBox{Location=new Point(24,110),Width=540,UseSystemPasswordChar=true};
   var save=new Button{Text="保存",Location=new Point(370,194),Width=90};
   var cancel=new Button{Text="取消",Location=new Point(474,194),Width=90,DialogResult=DialogResult.Cancel};
   f.Controls.AddRange(new Control[]{new Label{Text="Tunnel ID",Location=new Point(24,24),AutoSize=true},id,new Label{Text="连接凭据（留空保留原凭据）",Location=new Point(24,86),AutoSize=true},key,new Label{Text="凭据使用 Windows 当前用户加密。保存后下次重启连接生效。",Location=new Point(24,148),AutoSize=true},save,cancel});
   save.Click+=(s,e)=>{
    string value=id.Text.Trim();if(!Regex.IsMatch(value,@"^tunnel_[A-Za-z0-9_-]+$")){MessageBox.Show(f,"Tunnel ID 格式不正确。");return;}
    if((value!=old[0]||old[1].Length==0)&&key.Text.Trim().Length==0){MessageBox.Show(f,"更换 Tunnel ID 时请同时填写对应连接凭据。");return;}
    if(MessageBox.Show(f,"保存新配置？现有连接不会立即中断。请确认新隧道属于你本人，并检查现有命令授权设置。","确认配置",MessageBoxButtons.YesNo)!=DialogResult.Yes)return;
    string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
    try{string encrypted=old[1];if(key.Text.Trim().Length>0){if(Regex.IsMatch(key.Text.Trim(),@"[\r\n\0]")){MessageBox.Show(f,"凭据必须为单行，请重新复制。");return;}byte[] plain=Encoding.Unicode.GetBytes(key.Text.Trim());try{encrypted=BitConverter.ToString(System.Security.Cryptography.ProtectedData.Protect(plain,null,System.Security.Cryptography.DataProtectionScope.CurrentUser)).Replace("-","").ToLowerInvariant();}finally{Array.Clear(plain,0,plain.Length);}}
     CheckEncryptedCredential(encrypted);Directory.CreateDirectory(Path.GetDirectoryName(path));File.WriteAllLines(tmp,new[]{value,encrypted},new UTF8Encoding(false));var verify=File.ReadAllLines(tmp);if(verify.Length!=2||verify[0]!=value||verify[1]!=encrypted)throw new IOException("Temporary configuration verification failed");CommitConfig(tmp,path);pendingConfig=taskRunning;key.Clear();MessageBox.Show(f,"凭据设置已保存。当前连接保持不变，手动重连后使用新凭据。","保存成功");f.DialogResult=DialogResult.OK;f.Close();
    }catch(Exception ex){MessageBox.Show(f,ConfigError(ex)+Environment.NewLine+"错误编号："+ex.GetType().Name+" / 0x"+ex.HResult.ToString("X8"),"保存失败");}finally{try{if(File.Exists(tmp))File.Delete(tmp);}catch{}}
   };
   f.CancelButton=cancel;f.ShowDialog(this);
  }
 }
 DesktopMcpManager(){
  Text="NetConfiger Desktop MCP 管理器"; Icon=BrandIcon(); StartPosition=FormStartPosition.CenterScreen; Size=new Size(980,650); MinimumSize=new Size(920,550);
  BackColor=Color.FromArgb(245,247,250); Font=new Font("Microsoft YaHei UI",9F); ForeColor=Ink;
  var main=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(22),ColumnCount=1,RowCount=6};
  main.RowStyles.Add(new RowStyle(SizeType.Absolute,64));main.RowStyles.Add(new RowStyle(SizeType.Absolute,204));main.RowStyles.Add(new RowStyle(SizeType.Absolute,84));main.RowStyles.Add(new RowStyle(SizeType.Absolute,28));main.RowStyles.Add(new RowStyle(SizeType.Percent,100));main.RowStyles.Add(new RowStyle(SizeType.Absolute,32));
  Controls.Add(main);
  var header=new Panel{Dock=DockStyle.Fill};
  header.Controls.Add(new Label{Text="NetConfiger Desktop MCP",Font=new Font("Segoe UI",21,FontStyle.Bold),AutoSize=true,Location=new Point(0,0)});
  header.Controls.Add(new Label{Text="本地电脑管理 · OpenAI 安全隧道",ForeColor=Muted,AutoSize=true,Location=new Point(2,38)});
  var website=new LinkLabel{Text="https://netconfiger.com",AutoSize=true,Anchor=AnchorStyles.Top|AnchorStyles.Right,LinkColor=Blue,Location=new Point(720,12)};
  website.LinkClicked+=(s,e)=>OpenWebsite();
  header.Controls.Add(website);
  header.Resize+=(s,e)=>website.Left=Math.Max(400,header.ClientSize.Width-website.Width-8);
  main.Controls.Add(header,0,0);
  var statePanel=new Panel{Dock=DockStyle.Fill,BackColor=Color.White,Padding=new Padding(12)};
  status=new Label{Text="正在检测…",Font=new Font("Microsoft YaHei UI",15,FontStyle.Bold),AutoSize=true,Location=new Point(14,10)};
  detail=new Label{Text="",AutoSize=true,ForeColor=Muted,Location=new Point(16,43)};
  schedule=new Label{Text="",AutoSize=true,ForeColor=Muted,Location=new Point(16,68)};
  publicIp=new Label{Text="公网出口 IP：正在检测…",AutoSize=true,ForeColor=Ink,Location=new Point(16,94)};
  remoteStatus=new Label{Text="远程通信：正在检测…",AutoSize=true,ForeColor=Muted,Location=new Point(16,119)};
  proxy=new Label{Text="出站代理：检测中…",AutoSize=true,ForeColor=Muted,Location=new Point(16,144)};
  authStatus=new Label{Text="命令授权：逐次确认",AutoSize=true,ForeColor=Muted,Location=new Point(16,169)};
  statePanel.Controls.AddRange(new Control[]{status,detail,schedule,publicIp,remoteStatus,proxy,authStatus});main.Controls.Add(statePanel,0,1);
  var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(0,7,0,0),WrapContents=true};
  start=Make("启动",true);stop=Make("停止",false);restart=Make("重启",false);auto=Make("自启动",false);refresh=Make("刷新",false);logs=Make("日志目录",false);config=Make("隧道凭据",false);proxyConfig=Make("代理设置",false);auth=Make("授权设置",false);
  buttons.Controls.AddRange(new Control[]{start,stop,restart,auto,refresh,logs,config,proxyConfig,auth});main.Controls.Add(buttons,0,2);
  main.Controls.Add(new Label{Text="最近运行记录",Font=new Font(Font,FontStyle.Bold),Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,3);
  output=new TextBox{Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,Dock=DockStyle.Fill,BackColor=Color.White,BorderStyle=BorderStyle.FixedSingle,Font=new Font("Consolas",9),WordWrap=true};
  main.Controls.Add(output,0,4);
  main.Controls.Add(new Label{Text="关闭或最小化窗口将隐藏到系统托盘。停止服务将断开 ChatGPT。",ForeColor=Muted,Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,5);
  start.Click+=async (s,e)=>await Act("start");stop.Click+=async (s,e)=>{if(MessageBox.Show("停止后 ChatGPT 将无法访问本机。确定停止？","停止服务",MessageBoxButtons.YesNo,MessageBoxIcon.Question)==DialogResult.Yes)await Act("stop");};
  restart.Click+=async (s,e)=>await Act("restart");auto.Click+=async (s,e)=>await Act(autoEnabled?"disable-auto":"enable-auto");
  refresh.Click+=async (s,e)=>await ManualRefresh();logs.Click+=(s,e)=>OpenLogs();
  config.Click+=(x,y)=>ShowTunnelConfig();proxyConfig.Click+=(x,y)=>ShowConfig(); SetupTray(); auth.Click+=(s,e)=>ShowAuthorization(); RefreshAuthorization(); timer=new Timer{Interval=5000};timer.Tick+=async(s,e)=>{RefreshAuthorization();await UpdateState();};ipTimer=new Timer{Interval=60000};ipTimer.Tick+=async(s,e)=>await UpdatePublicIp();Shown+=async(s,e)=>{timer.Start();ipTimer.Start();await Task.WhenAll(UpdateState(),UpdatePublicIp());};FormClosed+=(s,e)=>{timer.Stop();ipTimer.Stop();};
 }
  string AuthorizationPath(){
#if GUI_FIXTURE
  return Path.Combine(root,"managed-runtime","test-state","authorization-mode.txt");
#else
  return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"OpenAI-Local-Desktop-MCP","authorization-mode.txt");
#endif
 }
 long UnixNow(){return (long)(DateTime.UtcNow-new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc)).TotalSeconds;}
 string ReadAuthorization(){try{return File.ReadAllText(AuthorizationPath()).Trim();}catch{return "ask";}}
 void RefreshAuthorization(){
  string v=ReadAuthorization();long until;
  if(v=="always"){authStatus.Text="命令授权：持续全允许（信任整个隧道）";authStatus.ForeColor=Color.DarkRed;}
  else if(v.StartsWith("until:")&&long.TryParse(v.Substring(6),out until)&&until>UnixNow()&&until<=UnixNow()+28800){authStatus.Text="命令授权：临时全允许，截止 "+new DateTime(1970,1,1,0,0,0,DateTimeKind.Utc).AddSeconds(until).ToLocalTime().ToString("MM-dd HH:mm:ss");authStatus.ForeColor=Color.DarkOrange;}
  else{authStatus.Text="命令授权：逐次确认";authStatus.ForeColor=Muted;}
 }
 void SaveAuthorization(string value){
  string p=AuthorizationPath();Directory.CreateDirectory(Path.GetDirectoryName(p));string tmp=p+"."+Guid.NewGuid().ToString("N")+".tmp";
  try{File.WriteAllText(tmp,value,new UTF8Encoding(false));CommitConfig(tmp,p);if(File.ReadAllText(p)!=value)throw new IOException("Authorization readback mismatch");}
  finally{if(File.Exists(tmp))File.Delete(tmp);}
  RefreshAuthorization();
 }
 void ShowAuthorization(){
  using(var f=new Form{Text="本机命令授权设置",Size=new Size(640,390),StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false}){
   var tip=new Label{Text="全允许会信任整个 OpenAI 隧道，不能限制为当前对话。\r\n允许的命令可能读取、修改或删除本机文件、启动程序。\r\n撤销仅阻止后续自动授权，不会中止已经执行的命令。",Location=new Point(18,16),Size=new Size(590,80)};
   var now=new Label{Text=authStatus.Text,Location=new Point(18,102),Size=new Size(590,25)};
   var ask=new Button{Text="恢复逐次确认（撤销全允许）",Location=new Point(18,140),Width=280,Height=36};
   var duration=new ComboBox{Location=new Point(18,192),Width=145,DropDownStyle=ComboBoxStyle.DropDownList};
   duration.Items.AddRange(new object[]{"30 分钟","2 小时","8 小时"});duration.SelectedIndex=1;
   var temp=new Button{Text="临时全允许",Location=new Point(175,188),Width=150,Height=36};
   var always=new Button{Text="持续全允许",Location=new Point(18,240),Width=150,Height=36,ForeColor=Color.DarkRed};
   var close=new Button{Text="关闭",Location=new Point(510,290),Width=90,DialogResult=DialogResult.Cancel};
   Action<string> save=value=>{try{SaveAuthorization(value);f.Close();}catch{MessageBox.Show(f,"无法保存授权模式，原状态未确认。","操作失败");}};
   ask.Click+=(x,y)=>save("ask");
   temp.Click+=(x,y)=>{if(MessageBox.Show(f,"允许选定时间内的全部隧道工具调用？","确认临时授权",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes)save("until:"+(UnixNow()+new int[]{1800,7200,28800}[duration.SelectedIndex]));};
   always.Click+=(x,y)=>{if(MessageBox.Show(f,"持续信任此隧道的全部工具调用，直至手动撤销？\r\n请仅在你信任此连接时开启。","确认持续全允许",MessageBoxButtons.YesNo,MessageBoxIcon.Warning,MessageBoxDefaultButton.Button2)==DialogResult.Yes)save("always");};
   f.Controls.AddRange(new Control[]{tip,now,ask,duration,temp,always,close});f.CancelButton=close;f.ShowDialog(this);
  }
 }
 void OpenLogs(){try{Process.Start("explorer.exe","\""+Path.Combine(root,"managed-runtime")+"\"");}catch(Exception){MessageBox.Show(this,"无法打开日志目录，请检查安装目录。");}}
 void SaveProxy(string path,string value){EnsureTaskMatches();Directory.CreateDirectory(Path.GetDirectoryName(path));string tmp=path+"."+Guid.NewGuid().ToString("N")+".tmp";try{File.WriteAllText(tmp,value,new UTF8Encoding(false));CommitConfig(tmp,path);if(File.ReadAllText(path)!=value)throw new IOException("Proxy config readback mismatch");}finally{if(File.Exists(tmp))File.Delete(tmp);}}
 void ShowConfig(){if(busy){MessageBox.Show(this,"后台操作正在执行，请稍后再修改代理设置。");return;}try{EnsureTaskMatches();}catch(Exception ex){MessageBox.Show(this,ex.Message,"代理设置");return;}
  string path=Path.Combine(root,"managed-runtime","tunnel-proxy.txt");
  using(var f=new Form{Text="隧道出站代理设置",Size=new Size(640,360),StartPosition=FormStartPosition.CenterParent,MinimizeBox=false,MaximizeBox=false}){
   var tip=new Label{Text="仅配置官方隧道的出站代理，不修改系统代理。\r\nSOCKS5 会自动经本地桥转换（隧道客户端只认 HTTP 代理）。保存后需重启服务。",Location=new Point(18,14),Size=new Size(590,58)};
   var lblProto=new Label{Text="协议",Location=new Point(18,88),AutoSize=true};
   var proto=new ComboBox{Location=new Point(76,84),Width=120,DropDownStyle=ComboBoxStyle.DropDownList};
   proto.Items.AddRange(new object[]{"HTTP","HTTPS","SOCKS5"});
   var lblHost=new Label{Text="主机",Location=new Point(220,88),AutoSize=true};
   var hostBox=new TextBox{Location=new Point(266,84),Width=200,Text="127.0.0.1"};
   var lblPort=new Label{Text="端口",Location=new Point(480,88),AutoSize=true};
   var portBox=new TextBox{Location=new Point(520,84),Width=95};
   var lblUser=new Label{Text="用户名",Location=new Point(18,126),AutoSize=true};
   var userBox=new TextBox{Location=new Point(76,122),Width=190};
   var lblPass=new Label{Text="密码",Location=new Point(286,126),AutoSize=true};
   var passBox=new TextBox{Location=new Point(332,122),Width=200,UseSystemPasswordChar=true};
   var hint=new Label{Text="本地无认证代理：用户名 / 密码留空即可。",Location=new Point(18,156),AutoSize=true,ForeColor=Muted};
   var save=new Button{Text="保存",Location=new Point(420,196),Width=90};
   var clearBtn=new Button{Text="清除（直连）",Location=new Point(300,196),Width=110};
   var cancel=new Button{Text="取消",Location=new Point(520,196),Width=95,DialogResult=DialogResult.Cancel};
   try{
    string raw=File.Exists(path)?File.ReadAllText(path).Trim():"";
    if(raw.Length>0){
     Uri u;
     if(Uri.TryCreate(raw,UriKind.Absolute,out u)){
      string sc=u.Scheme.ToLowerInvariant();
      proto.SelectedIndex=(sc=="http")?0:(sc=="https")?1:2;
      hostBox.Text=u.Host;
      if(u.Port>0)portBox.Text=u.Port.ToString();
      string ui=u.UserInfo;
      if(ui.Length>0){
       int ci=ui.IndexOf(':');
       if(ci>=0){userBox.Text=Uri.UnescapeDataString(ui.Substring(0,ci));passBox.Text=Uri.UnescapeDataString(ui.Substring(ci+1));}
       else{userBox.Text=Uri.UnescapeDataString(ui);}
      }
     }
    }
   }catch{}
   if(proto.SelectedIndex<0)proto.SelectedIndex=2;
   save.Click+=(sender,e)=>{
    try{
     string scheme=((string)proto.SelectedItem).ToLowerInvariant();
     string host=hostBox.Text.Trim();
     string ps=portBox.Text.Trim();
     int port=0;
     if(host.Length==0){MessageBox.Show("请填写代理主机地址。");return;}
     if(!int.TryParse(ps,out port)||port<1||port>65535){MessageBox.Show("端口无效（1-65535）。");return;}
     string un=userBox.Text.Trim();
     string pw=passBox.Text;
     string url;
     if(un.Length>0||pw.Length>0){
      if(un.Length==0){MessageBox.Show("填写密码时必须同时填写用户名。");return;}
      url=scheme+"://"+Uri.EscapeDataString(un)+":"+Uri.EscapeDataString(pw)+"@"+(host.Contains(":")&&!host.StartsWith("[")?"["+host+"]":host)+":"+port;
     }else{
      url=scheme+"://"+(host.Contains(":")&&!host.StartsWith("[")?"["+host+"]":host)+":"+port;
     }
          Uri parsed;
     if(!Uri.TryCreate(url,UriKind.Absolute,out parsed)||String.IsNullOrEmpty(parsed.Host)||parsed.AbsolutePath!="/"||parsed.Query!=""||parsed.Fragment!=""||parsed.Port!=port){MessageBox.Show(f,"代理地址格式不正确。");return;}
     if((scheme=="http"||scheme=="https")&&parsed.UserInfo.Length!=0){MessageBox.Show(f,"当前 HTTP/HTTPS 隧道代理不支持填写认证信息；SOCKS5 支持用户名和密码。");return;}
     SaveProxy(path,parsed.AbsoluteUri);
     f.DialogResult=DialogResult.OK;f.Close();
    }catch{MessageBox.Show("代理设置保存失败。");}
   };
   clearBtn.Click+=(sender,e)=>{try{SaveProxy(path,"");f.DialogResult=DialogResult.OK;f.Close();}catch{MessageBox.Show("清除失败。");}};
   f.Controls.AddRange(new Control[]{tip,lblProto,proto,lblHost,hostBox,lblPort,portBox,lblUser,userBox,lblPass,passBox,hint,save,clearBtn,cancel});
   f.CancelButton=cancel;
   if(f.ShowDialog(this)==DialogResult.OK){pendingConfig=taskRunning;MessageBox.Show(this,taskRunning?"代理配置已保存，手动重连后生效。":"代理配置已保存，下次启动生效。");}
  }
 }
 Button Make(string label,bool primary){return new Button{Text=label,Width=104,Height=32,FlatStyle=FlatStyle.Flat,BackColor=primary?Blue:Color.White,ForeColor=primary?Color.White:Ink,Margin=new Padding(0,0,8,0),UseVisualStyleBackColor=false};}
 string Run(string args){
  var p=new ProcessStartInfo{FileName=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),"schtasks.exe"),Arguments=args,UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
  using(var proc=Process.Start(p)){string a=proc.StandardOutput.ReadToEnd();string b=proc.StandardError.ReadToEnd();proc.WaitForExit();if(proc.ExitCode!=0)throw new Exception("任务操作失败 ("+proc.ExitCode+") "+b);return a;}
 }
 dynamic TaskFolder(){var t=Type.GetTypeFromProgID("Schedule.Service");if(t==null)throw new InvalidOperationException("Windows 计划任务服务不可用");dynamic svc=Activator.CreateInstance(t);svc.Connect();return svc.GetFolder("\\");}
  dynamic RegisteredTask(){return TaskFolder().GetTask(TaskName);}
 bool TaskMatches(dynamic t){try{dynamic actions=t.Definition.Actions;return (int)actions.Count==1&&String.Equals(Path.GetFullPath(((string)actions.Item(1).Path).Trim('"')),Path.Combine(root,"managed-runtime","SupervisorHost.exe"),StringComparison.OrdinalIgnoreCase);}catch{return false;}}
 void EnsureTaskMatches(){if(!TaskMatches(RegisteredTask()))throw new InvalidOperationException("此管理界面与后台安装目录不一致，请打开当前已安装版本的管理界面。");}
 string Query(){
  dynamic t=RegisteredTask();int state=(int)t.State;int enabled=0;
  dynamic triggers=t.Definition.Triggers;for(int i=1;i<=(int)triggers.Count;i++){dynamic tr=triggers.Item(i);if((int)tr.Type==9&&(bool)tr.Enabled)enabled++;}
  return (state==4?"Running":state==3?"Ready":state==1?"Disabled":"Other")+"|"+((bool)t.Enabled)+"|"+enabled+"|"+TaskMatches(t);
 }
 void SetAuto(bool enable){
  EnsureTaskMatches();dynamic folder=TaskFolder();dynamic task=folder.GetTask(TaskName);dynamic def=task.Definition;
  dynamic trs=def.Triggers;bool found=false;for(int i=(int)trs.Count;i>=1;i--){dynamic tr=trs.Item(i);if((int)tr.Type==9){tr.Enabled=enable;found=true;}else trs.Remove(i);}if(!found){dynamic tr=trs.Create(9);tr.UserId=def.Principal.UserId;tr.Enabled=enable;}
  def.Settings.Enabled=true;
  folder.RegisterTaskDefinition(TaskName,def,6,def.Principal.UserId,null,3,null);if((Query().Split('|')[2]!="0")!=enable)throw new InvalidOperationException("自启动设置未通过回读验证。");
 }
 string[] HostSnapshot(){try{string[] a;using(var f=new FileStream(Path.Combine(root,"managed-runtime","supervisor-state.txt"),FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete))using(var r=new StreamReader(f)){a=r.ReadToEnd().TrimEnd('\r','\n').Split(new[]{"\r\n","\n"},StringSplitOptions.None);}return a.Length==6?a:new string[0];}catch{return new string[0];}}
 bool HostAlive(string[] a){
  try{if(a.Length!=6)return false;using(var p=Process.GetProcessById(Int32.Parse(a[2])))return !p.HasExited&&p.StartTime.ToUniversalTime().Ticks==Int64.Parse(a[3])&&String.Equals(p.MainModule.FileName,Path.Combine(root,"managed-runtime","SupervisorHost.exe"),StringComparison.OrdinalIgnoreCase);}
  catch{return false;}
 }
 bool SupervisorOccupied(){try{using(var m=System.Threading.Mutex.OpenExisting(SupervisorMutex))return true;}catch(System.Threading.WaitHandleCannotBeOpenedException){return false;}catch{return true;}}
 bool HasPendingConfiguration(string[] a){
  try{if(!HostAlive(a))return false;using(var p=Process.GetProcessById(Int32.Parse(a[4]))){
   if(p.HasExited||!String.Equals(p.MainModule.FileName,Path.Combine(root,"tunnel-client-runtime.exe"),StringComparison.OrdinalIgnoreCase))return false;
   DateTime runtimeStarted=p.StartTime.ToUniversalTime();
   foreach(string path in new[]{TunnelConfigPath(),Path.Combine(root,"managed-runtime","tunnel-proxy.txt")})if(File.Exists(path)&&File.GetLastWriteTimeUtc(path)>runtimeStarted)return true;
  }}catch{}return false;
 }
 string HostMessage(string code){
  if(code.EndsWith("_STARTUP_RETRY_LIMIT"))return "多次启动失败，已停止自动重试。请查看运行记录："+code; if(code=="CREDENTIAL_MISSING")return "未配置连接凭据";
  if(code=="CREDENTIAL_INVALID"||code=="CREDENTIAL_DECRYPT_FAILED"||code=="TUNNEL_ID_INVALID")return "隧道凭据无效或无法解密，请重新保存连接设置";
  if(code=="PORT_OCCUPIED")return "健康检查端口 18789 已被占用，请检查旧版连接";
  if(code=="COMPONENT_MISSING")return "运行组件缺失，请重新安装";
  if(code.StartsWith("PROXY_"))return "代理连接组件异常，请检查代理设置";
  if(code.Contains("JOB_"))return "后台进程管理初始化失败，请检查系统权限";
  if(code.StartsWith("STARTUP_TIMEOUT"))return "本地隧道启动超时，正在重试";
  if(code.StartsWith("HEALTH_LOST"))return "本地隧道健康检查失败，正在恢复";
  if(code.StartsWith("RUNTIME_EXIT_"))return "隧道异常退出（退出码 "+code.Split('_')[2]+"）";
  if(code=="WAITING_FOR_HEALTH")return "隧道已启动，正在等待健康检查";
  if(code=="CHECKING_CONFIGURATION")return "正在检查连接配置";
  if(code=="LOCAL_READY")return "本地隧道已就绪";
  if(code=="USER_STOP")return "已断开连接";
  if(code.StartsWith("RUNTIME_CREATE_"))return "隧道程序无法启动，请检查安装文件和系统权限（"+code+"）";if(code.StartsWith("START_ERROR_")||code.StartsWith("HOST_ERROR_"))return "后台程序异常，请查看运行记录（"+code+"）";return "后台启动异常："+code;
 }
 bool HealthPortOccupied(){foreach(var endpoint in System.Net.NetworkInformation.IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners())if(endpoint.Port==HealthPort)return true;return false;}
 void StartNative(){
  EnsureTaskMatches();
  if(!File.Exists(TunnelConfigPath()))throw new InvalidOperationException("请先配置隧道 ID 和连接凭据。");
  var initial=HostSnapshot();if(HostAlive(initial)&&Ready(Health()))return;
  dynamic t=RegisteredTask();bool already=HostAlive(initial)||((int)t.State)==4;
  if(!already){
   if(SupervisorOccupied()||HealthPortOccupied())throw new InvalidOperationException("检测到其他后台或端口占用，不能重复启动。");
   if(!(bool)t.Enabled)t.Enabled=true;t.Run(null);
  }
  var deadline=DateTime.UtcNow.AddSeconds(65);
  while(DateTime.UtcNow<deadline){
   var a=HostSnapshot();bool fresh=a.Length==6&&(initial.Length!=6||a[2]!=initial[2]||a[3]!=initial[3]||already);
   if(fresh&&a[0]=="failed")throw new InvalidOperationException(HostMessage(a[1]));
   if(fresh&&a[0]=="running"&&HostAlive(a)&&Ready(Health()))return;
   System.Threading.Thread.Sleep(300);
  }
  var last=HostSnapshot();throw new InvalidOperationException("启动尚未确认。"+(last.Length==6?HostMessage(last[1]):"请检查计划任务及日志。"));
 }
 void StopNative(){
  EnsureTaskMatches();var a=HostSnapshot();dynamic t=RegisteredTask();
  if(HostAlive(a)){
   try{using(var signal=System.Threading.EventWaitHandle.OpenExisting(StopEvent))signal.Set();}
   catch(System.Threading.WaitHandleCannotBeOpenedException){if((int)t.State==4)t.Stop(0);else throw new InvalidOperationException("后台停止入口不可用，未强制结束其他进程。");}
  }else if((int)t.State==4)t.Stop(0);
  else if(SupervisorOccupied()||HealthPortOccupied())throw new InvalidOperationException("检测到其他后台或端口占用，未停止非本安装的进程。");
  var end=DateTime.UtcNow.AddSeconds(20);
  while(DateTime.UtcNow<end){if(!HostAlive(HostSnapshot())&&!SupervisorOccupied()&&!HealthPortOccupied()&&(int)RegisteredTask().State!=4)return;System.Threading.Thread.Sleep(250);}
  throw new InvalidOperationException("后台停止尚未确认，未重复启动。请检查日志。");
 }
 string Health(){try{var req=(HttpWebRequest)WebRequest.Create("http://127.0.0.1:"+HealthPort+"/health");req.Proxy=null;req.Timeout=1800;req.ReadWriteTimeout=1800;using(var res=req.GetResponse())using(var r=new StreamReader(res.GetResponseStream()))return r.ReadToEnd();}catch{return "";}}
 bool Ready(string h){return Regex.IsMatch(h,"\"ready\"\\s*:\\s*true")&&Regex.IsMatch(h,"\"live\"\\s*:\\s*true");}
 string Tail(string file){try{using(var f=new FileStream(file,FileMode.Open,FileAccess.Read,FileShare.ReadWrite|FileShare.Delete)){f.Seek(Math.Max(0,f.Length-10000),SeekOrigin.Begin);using(var r=new StreamReader(f))return r.ReadToEnd();}}catch{return "";}}
 static string ProbePublicIp(){
  var req=(HttpWebRequest)WebRequest.Create("https://api.ipify.org");
  req.Proxy=null;req.Timeout=3500;req.ReadWriteTimeout=3500;req.AllowAutoRedirect=false;
  using(var res=req.GetResponse())using(var reader=new StreamReader(res.GetResponseStream())){
   IPAddress ip;var raw=reader.ReadToEnd().Trim();
   if(!IPAddress.TryParse(raw,out ip))throw new IOException("Invalid IP response");
   return ip.ToString();
  }
 }
 async Task UpdatePublicIp(){
  if(ipBusy)return;ipBusy=true;
   try{var ip=await Task.Run(()=>ProbePublicIp());if(!IsDisposed)publicIp.Text="本机公网 IP（直连检测，非隧道出口）："+ip+"  ·  "+DateTime.Now.ToString("HH:mm:ss");}
  catch{if(!IsDisposed)publicIp.Text="公网出口 IP：检测失败（可点击刷新）";}
  finally{ipBusy=false;}
 }
 string RemoteState(string h){
  if(!Ready(h))return "本地隧道未就绪";
  var match=Regex.Match(h,"\"instance_id\"\\s*:\\s*\"([^\"]+)\"");
  if(!match.Success)return "远程状态未确认";
  var lines=Tail(Path.Combine(root,"managed-runtime","tunnel.log")).Split('\n');
  for(int i=lines.Length-1;i>=0;i--){
   string line=lines[i];if(!line.Contains("client_instance_id="+match.Groups[1].Value+" "))continue;
   if(line.Contains("poll failed; backing off")){
    if(line.Contains("unsupported_country_region_territory"))return "远程服务拒绝连接：地区不受支持（403）";
    if(line.Contains("status_code=401"))return "远程服务拒绝连接：身份验证失败（401）";
    return "远程通信异常，正在重试";
   }
   if(line.Contains("dispatcher forwarded command to MCP server")||line.Contains("dispatcher acknowledged notification with control plane"))return "曾收到远程请求，当前会话仍需验证";
  }
  return "远程连接未确认（本地就绪不代表在线）";
 }
  void EnableButtons(bool on){start.Enabled=stop.Enabled=restart.Enabled=auto.Enabled=refresh.Enabled=config.Enabled=proxyConfig.Enabled=on;trayStart.Enabled=trayStop.Enabled=trayRestart.Enabled=on;}
 async Task ManualRefresh(){
  if(busy){MessageBox.Show(this,"后台操作正在执行，完成后会自动刷新。");return;}if(manualRefreshing)return;manualRefreshing=true;
  refresh.Enabled=false;refresh.Text="刷新中…";
  try{while(refreshing)await Task.Delay(50);await Task.WhenAll(UpdateState(),UpdatePublicIp());}
  finally{if(!IsDisposed){manualRefreshing=false;refresh.Text="刷新";refresh.Enabled=!busy;}}
 }
 async Task UpdateState(){if(busy||refreshing||IsDisposed)return;refreshing=true;try{
  string[] state=await Task.Run(()=>Query().Split('|'));string h=await Task.Run(()=>Health());
  var snapshot=HostSnapshot(); bool hostAlive=HostAlive(snapshot); bool occupied=SupervisorOccupied(); bool ready=Ready(h);bool same=state.Length>3&&state[3]=="True"; if(hostAlive&&ready)pendingConfig=HasPendingConfiguration(snapshot); autoEnabled=state.Length>2&&state[2]!="0"&&state[1]=="True";
   string remote=await Task.Run(()=>RemoteState(h));
   remoteStatus.Text="远程通信："+remote;
   try{
    string pf=Path.Combine(root,"managed-runtime","tunnel-proxy.txt");
    string pv=File.Exists(pf)?File.ReadAllText(pf).Trim():"";
    if(pv.Length==0){proxy.Text=pendingConfig?"代理配置：直连（待重连生效）":"出站代理配置：直连（未配置）";proxy.ForeColor=Muted;}
    else{
     string bi="";
     try{
      string sl=Path.Combine(root,"managed-runtime","supervisor.log");
      if(File.Exists(sl)){
       string[] ls=Tail(sl).Split('\n');
       for(int i=ls.Length-1;i>=0;i--){ if(ls[i].Contains("PROXY_BRIDGE_READY")&&hostAlive&&ready){ Match mm=Regex.Match(ls[i],"port=(\\d+)"); if(mm.Success)bi="（桥接端口 "+mm.Groups[1].Value+"）"; break; } }
      }
     }catch{}
     Uri safeProxy;proxy.Text="出站代理配置："+(Uri.TryCreate(pv,UriKind.Absolute,out safeProxy)?safeProxy.Scheme+"://"+safeProxy.Host+":"+safeProxy.Port:"配置无效")+(pendingConfig?"（待重连生效）":bi);proxy.ForeColor=Ink;
    }
   }catch{}
  bool failed=remote.Contains("拒绝")||remote.Contains("异常");
  remoteStatus.ForeColor=failed?Color.DarkRed:Muted;
  status.Text=failed?"● 远程连接异常":ready?"● 本地服务就绪（远程另行核验）":state[0]=="Running"?"● 正在启动或连接异常":"● 服务未运行";
  if(!same)status.Text="● 管理界面与后台版本不一致";else if(!hostAlive&&(occupied||ready)&&state[0]!="Running")status.Text="● 检测到未受本界面管理的连接"; else if(snapshot.Length==6&&(!ready||!hostAlive)&&snapshot[0]!="stopped")status.Text="● "+HostMessage(snapshot[1]);
  status.ForeColor=(failed||!same||(!hostAlive&&(occupied||ready))||(snapshot.Length==6&&snapshot[0]=="failed"))?Color.DarkRed:ready?Color.FromArgb(22,128,75):Color.FromArgb(180,100,20);
  detail.Text="隧道健康检查："+(ready?"通过":"未通过")+"   ·   本机端口："+HealthPort+(pendingConfig?"   ·   设置待重连生效":"")+((DateTime.UtcNow-lastActionAt).TotalSeconds<45?"   ·   "+lastAction:"");
  schedule.Text="后台任务："+(state[0]=="Running"?"运行中":state[0]=="Ready"?"就绪":state[0]=="Disabled"?"已禁用":"未知")+"   ·   登录时自动启动："+(autoEnabled?"已启用":"已关闭");
  auto.Text=autoEnabled?"关闭自启动":"开启自启动";
  string v=await Task.Run(()=>Tail(Path.Combine(root,"managed-runtime","supervisor.log")));if(output.Text!=v){output.Text=v;output.SelectionStart=output.TextLength;output.ScrollToCaret();}
  taskRunning=hostAlive||occupied||ready||state[0]=="Running";start.Enabled=same&&!busy&&!taskRunning;stop.Enabled=restart.Enabled=same&&!busy&&(hostAlive||state[0]=="Running");auto.Enabled=config.Enabled=proxyConfig.Enabled=same&&!busy;refresh.Enabled=!busy&&!manualRefreshing;
  trayStart.Enabled=start.Enabled;trayStop.Enabled=stop.Enabled;trayRestart.Enabled=restart.Enabled;
  // Keep the NetConfiger icon in all tray states; tooltip shows live status.
  tray.Text=failed?"NetConfiger Desktop MCP - 连接异常":ready?"NetConfiger Desktop MCP - 本地就绪":taskRunning?"NetConfiger Desktop MCP - 启动中":"NetConfiger Desktop MCP - 已停止";
 }catch(Exception ex){status.Text="● 无法读取后台状态";status.ForeColor=Color.DarkRed;detail.Text="检查计划任务及运行目录，错误编号："+ex.HResult.ToString("X8");if(!busy){EnableButtons(false);refresh.Enabled=true;}}finally{refreshing=false;}}
 void ShowActionError(string error,string label){
#if GUI_FIXTURE
  // The isolated UI fixture must never leave a modal dialog on the real desktop.
  lastAction=label+"未完成："+error;
#else
  MessageBox.Show(this,error,label+"失败",MessageBoxButtons.OK,MessageBoxIcon.Error);
#endif
 }
 async Task Act(string action){
  if(busy){MessageBox.Show(this,"另一项后台操作正在执行，请勿重复点击。");return;}
  busy=true;EnableButtons(false);
  string label=action=="start"?"启动连接":action=="stop"?"停止连接":action=="restart"?"重新连接":action=="enable-auto"?"开启自启动":"关闭自启动";
  status.Text="● 正在"+label+"…";status.ForeColor=Blue;
  bool success=false;string error=null;
  try{
   while(refreshing)await Task.Delay(50);
   status.Text="● 正在"+label+"…";
   await Task.Run(()=>{
    if(action=="disable-auto")SetAuto(false);
    else if(action=="enable-auto")SetAuto(true);
    else if(action=="start")StartNative();
    else if(action=="stop")StopNative();
    else if(action=="restart"){StopNative();StartNative();}
    else throw new InvalidOperationException("未知操作");
   });
   success=true;if(action=="start"||action=="restart")pendingConfig=false;
  }catch(Exception ex){error=ex is InvalidOperationException?ex.Message:"后台操作失败，错误编号："+ex.HResult.ToString("X8");}
  finally{busy=false;}
  await UpdateState();
  if(!IsDisposed){lastAction=label+(success?"成功":"未完成")+" "+DateTime.Now.ToString("HH:mm:ss");lastActionAt=DateTime.UtcNow;detail.Text=lastAction+(pendingConfig?" · 配置待重连生效":"");if(!success){status.Text="● "+label+"未完成";status.ForeColor=Color.DarkRed;ShowActionError(error,label);}}
 }
}