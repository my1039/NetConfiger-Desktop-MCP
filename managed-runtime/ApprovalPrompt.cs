using System;
using System.Drawing;
using System.Text;
using System.Windows.Forms;
class ApprovalPrompt {
 [STAThread] static int Main(){
  string payload;
  try{
   using(var input=Console.OpenStandardInput())
   using(var reader=new System.IO.StreamReader(input,new UTF8Encoding(false,true),false,4096)){
    var buffer=new char[4096];var text=new StringBuilder();int count;
    while((count=reader.Read(buffer,0,buffer.Length))>0){if(text.Length+count>65536)return 2;text.Append(buffer,0,count);}
    payload=text.ToString();
   }
  }catch{return 3;}
  if(String.IsNullOrWhiteSpace(payload)||payload.Length>65536)return 2;
  Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
  using(var f=new Form{Text="Local MCP · 本机命令授权",Size=new Size(760,520),StartPosition=FormStartPosition.CenterScreen,TopMost=true,MinimizeBox=false,MaximizeBox=false}){
   var layout=new TableLayoutPanel{Dock=DockStyle.Fill,Padding=new Padding(16),ColumnCount=1,RowCount=3};
   layout.RowStyles.Add(new RowStyle(SizeType.Absolute,76));layout.RowStyles.Add(new RowStyle(SizeType.Percent,100));layout.RowStyles.Add(new RowStyle(SizeType.Absolute,44));f.Controls.Add(layout);
   layout.Controls.Add(new Label{Dock=DockStyle.Fill,Text="OpenAI 隧道收到工具调用。无法确认具体对话身份。\r\n请核对下方完整工具名与参数；仅批准本次请求。未批准自动拒绝。",Font=new Font("Microsoft YaHei UI",10)},0,0);
   layout.Controls.Add(new TextBox{Dock=DockStyle.Fill,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Both,WordWrap=false,Text=payload,Font=new Font("Consolas",10)},0,1);
   var buttons=new FlowLayoutPanel{Dock=DockStyle.Fill,FlowDirection=FlowDirection.RightToLeft};
   var no=new Button{Text="拒绝",Width=110,DialogResult=DialogResult.Cancel};var yes=new Button{Text="仅批准此次",Width=130,DialogResult=DialogResult.OK};
   buttons.Controls.Add(no);buttons.Controls.Add(yes);layout.Controls.Add(buttons,0,2);f.CancelButton=no;
   using(var t=new Timer{Interval=18000}){t.Tick+=(s,e)=>{t.Stop();f.DialogResult=DialogResult.Cancel;f.Close();};f.Shown+=(s,e)=>{no.Focus();t.Start();};return f.ShowDialog()==DialogResult.OK?0:2;}
  }
 }
}