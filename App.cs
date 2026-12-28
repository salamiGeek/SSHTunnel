using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Diagnostics;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Text.Json;
using Microsoft.Win32;
using System.Threading;
using System.Net.NetworkInformation;

[assembly:System.Reflection.AssemblyVersion("1.1.1.0")]
partial class App:Form {
    static readonly JsonSerializerOptions json=new JsonSerializerOptions{IncludeFields=true,WriteIndented=true};
    static string dir=Path.Combine(AppContext.BaseDirectory,"Data");
    static string config=Path.Combine(dir,"rules.json"), logFile=Path.Combine(dir,"tunnel.log");
    const string run="Software\\Microsoft\\Windows\\CurrentVersion\\Run";
    static string StartupName => string.Equals(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory),Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"SSHTunnel"),StringComparison.OrdinalIgnoreCase)?"SSHTunnel":"SSHTunnelPortable";
    static EventWaitHandle show;
    List<Tunnel> items=new List<Tunnel>();
    NotifyIcon tray=new NotifyIcon();
    ListView list=new ListView();
    TextBox logs=new TextBox();
    CheckBox login=new CheckBox();
    Button toggle;
    bool exiting;
    static Color blue=Color.FromArgb(23,88,190), ink=Color.FromArgb(25,44,72);
    static Font normal=new Font("Microsoft YaHei UI",10);
    static Button Btn(Control f,string title,int x,int y,int w,Action action,bool primary=false){
        var b=new Button{Text=title,Left=x,Top=y,Width=w,Height=36,FlatStyle=FlatStyle.Flat,BackColor=primary?blue:Color.White,ForeColor=primary?Color.White:ink,Cursor=Cursors.Hand};
        b.FlatAppearance.BorderColor=primary?blue:Color.FromArgb(203,214,229);
        b.Click+=(s,e)=>{try{action();}catch(Exception ex){MessageBox.Show(f,ex.Message,"SSH 隧道助手");}};
        f.Controls.Add(b);return b;
    }
    static Label LabelAt(Control f,string s,int x,int y,int w,int size=10){
        var l=new Label{Text=s,Left=x,Top=y,Width=w,Height=40,Font=new Font(normal.FontFamily,size,size>11?FontStyle.Bold:FontStyle.Regular),ForeColor=ink};
        f.Controls.Add(l);return l;
    }
    static Form Dialog(string title,int height){
        return new Form{Icon=brand,Text=title,Font=normal,BackColor=Color.WhiteSmoke,StartPosition=FormStartPosition.CenterParent,FormBorderStyle=FormBorderStyle.FixedDialog,MaximizeBox=false,MinimizeBox=false,ClientSize=new Size(580,height)};
    }
    static TextBox Field(Form f,string label,string value,int y,int w=380){
        LabelAt(f,label,22,y+3,146);
        var t=new TextBox{Left=170,Top=y,Width=w,Text=value};
        f.Controls.Add(t);return t;
    }
    void Edit(Tunnel old){
        var r=old==null?new Rule{Name="",Host="",Auto=false}:old.R;
        using(var f=Dialog(old==null?"添加隧道":"编辑隧道",555)){
            var name=Field(f,"隧道名称",r.Name,22);
            var host=Field(f,"SSH 别名或主机",r.Host,68);
            var local=Field(f,"本地端口",r.Local==0?"":r.Local.ToString(),114);
            var target=Field(f,"远端目标",r.Target,160);
            var remote=Field(f,"远端端口",r.Remote==0?"":r.Remote.ToString(),206);
            var key=Field(f,"私钥（可选）",r.Key,252,292);
            Btn(f,"浏览",470,248,80,()=>{using(var pick=new System.Windows.Forms.OpenFileDialog()){if(pick.ShowDialog(f)==DialogResult.OK)key.Text=pick.FileName;}});
            var user=Field(f,"用户名（可选）",r.User,298);
            var port=Field(f,"SSH 端口（可选）",r.Port==0?"":r.Port.ToString(),344);
            LabelAt(f,"可选项留空沿用 SSH 配置。目标地址从服务器访问，仅监听本机。",22,387,546);
            var auto=new CheckBox{Left=22,Top=434,Width=210,Checked=r.Auto,Text="应用启动时连接"};
            var retry=new CheckBox{Left=260,Top=434,Width=210,Checked=r.Retry,Text="断线自动重连"};
            f.Controls.AddRange(new Control[]{auto,retry});
            Btn(f,old!=null && old.Wanted?"保存并重启":"保存",398,488,152,()=>{
                var updated=new Rule{Name=name.Text.Trim(),User=user.Text.Trim(),Port=port.Text.Trim()==""?0:int.Parse(port.Text),Host=host.Text.Trim(),Local=int.Parse(local.Text),Target=target.Text.Trim(),Remote=int.Parse(remote.Text),Key=key.Text.Trim(),Auto=auto.Checked,Retry=retry.Checked};
                updated.Validate();
                if(items.Any(t=>t!=old && t.R.Local==updated.Local))throw new Exception("本地端口已配置。");
                bool restart=old!=null && old.Wanted;
                if(old==null){old=new Tunnel(updated,Log);items.Add(old);}else{old.Stop();old.R=updated;}
                Save();if(restart)old.Start();Reload();list.SelectedItems.Clear();list.Items[items.IndexOf(old)].Selected=true;UpdateRows();f.Close();
            },true);
            f.ShowDialog(this);
        }
    }
    void Keys(){
        using(var f=Dialog("RSA 密钥管理",420)){
            string folder=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),".ssh");
            var path=Field(f,"新密钥文件名","id_rsa_tunnel",22);
            LabelAt(f,"保存到 "+folder+"。请在 OpenSSH 窗口中设置口令。",22,66,540);
            var pub=new TextBox{Left=22,Top=162,Width=530,Height=148,ReadOnly=true,Multiline=true,ScrollBars=ScrollBars.Vertical,BackColor=Color.White};
            f.Controls.Add(pub);
            Action<string> load=p=>{
                string text=File.ReadAllText(p).Trim();
                if(!System.Text.RegularExpressions.Regex.IsMatch(text,@"^ssh-rsa [A-Za-z0-9+/=]+( [^\r\n]*)?$"))throw new Exception("请选择 RSA 公钥文件。");
                pub.Text=text;
            };
            Btn(f,"生成 RSA 3072",22,108,172,()=>{
                if(!System.Text.RegularExpressions.Regex.IsMatch(path.Text,@"^[A-Za-z0-9_-]{1,64}$"))throw new Exception("文件名仅支持字母、数字、下划线和短横线。");
                Directory.CreateDirectory(folder);var p=Path.Combine(folder,path.Text);
                if(File.Exists(p)||File.Exists(p+".pub"))throw new Exception("文件已存在，请更换名称。");
                var proc=Process.Start(new ProcessStartInfo(Path.Combine(AppContext.BaseDirectory,"OpenSSH","ssh-keygen.exe"),"-t rsa -b 3072 -f \""+p+"\""){UseShellExecute=true});
                
                Action finish=()=>{try{if(proc.ExitCode==0)load(p+".pub");else MessageBox.Show(f,"密钥生成未完成。");}catch(Exception ex){MessageBox.Show(f,ex.Message);}finally{proc.Dispose();}};
                var poll=new System.Windows.Forms.Timer{Interval=400};
                poll.Tick+=(s,e)=>{if(proc.HasExited){poll.Stop();poll.Dispose();if(!f.IsDisposed)finish();else proc.Dispose();}};
                poll.Start();
            },true);
            Btn(f,"打开已有公钥",208,108,158,()=>{using(var pick=new System.Windows.Forms.OpenFileDialog{InitialDirectory=folder,Filter="公钥|*.pub"}){if(pick.ShowDialog(f)==DialogResult.OK)load(pick.FileName);}});
            Btn(f,"复制公钥",380,108,172,()=>{if(pub.Text!="")Clipboard.SetText(pub.Text);});
            LabelAt(f,"将公钥添加到服务器的 authorized_keys 后才能使用新密钥。\n加密私钥需先通过 ssh-agent 解锁，才能在后台自动重连。",22,338,540).Height=70;
            string current=Path.Combine(folder,"id_rsa.pub");
            if(File.Exists(current))try{load(current);}catch(Exception){}
            f.ShowDialog(this);
        }
    }
    void Log(string msg){
        string line=DateTime.Now.ToString("MM-dd HH:mm:ss")+"   "+msg+Environment.NewLine;
        if(logs.TextLength>30000)logs.Clear();
        logs.AppendText(line);
        try{
            if(File.Exists(logFile)&&new FileInfo(logFile).Length>1048576){
                File.Copy(logFile,logFile+".1",true);File.WriteAllText(logFile,"");
            }
            File.AppendAllText(logFile,line);
        }catch(IOException){}
    }
    void Save(){
        File.WriteAllText(config+".tmp",JsonSerializer.Serialize(items.Select(t=>t.R).ToArray(),json));
        if(File.Exists(config))File.Replace(config+".tmp",config,config+".bak");else File.Move(config+".tmp",config);
    }
    Tunnel Selected(){
        if(list.SelectedIndices.Count==0)throw new Exception("请先选择一条隧道。");
        return items[list.SelectedIndices[0]];
    }
    void Toggle(Tunnel t){
        if(t.Wanted){t.Stop();t.R.Auto=false;Save();}else {t.R.Validate();t.R.Auto=true;Save();t.Start();}
        UpdateRows();
    }
    void Reload(){
        list.Items.Clear();
        foreach(var t in items)list.Items.Add(new ListViewItem(new[]{"","","","","",""}));
        if(items.Count>0)list.Items[0].Selected=true;
        UpdateRows();
    }
    void UpdateRows(){
        for(int i=0;i<items.Count;i++){
            var t=items[i];var r=t.R;var row=list.Items[i];
            string state=t.State;
            if(t.Online)state+="  "+(DateTime.UtcNow-t.Since).ToString(@"d\.hh\:mm\:ss");
            else if(t.Wanted && t.Due>DateTime.UtcNow && state=="等待重连")state+=" "+Math.Ceiling((t.Due-DateTime.UtcNow).TotalSeconds)+" 秒";
            string[] values={r.Name,state,"127.0.0.1:"+r.Local,r.Host,r.Target+":"+r.Remote,r.Auto?"是":"否"};
            for(int j=0;j<6;j++)if(row.SubItems[j].Text!=values[j])row.SubItems[j].Text=values[j];
            row.ForeColor=t.Online?Color.DarkGreen:t.Wanted?Color.DarkGoldenrod:t.State=="已停止"?ink:Color.Firebrick;
        }
        toggle.Text=list.SelectedIndices.Count>0 && Selected().Wanted?"停止":"启动";
        int count=items.Count(t=>t.Online);
        tray.Text="SSH 隧道助手 · "+count+"/"+items.Count+" 已连接";
        var statusIcon=items.Any(t=>!t.Wanted && t.State!="已停止")?error:items.Any(t=>t.Wanted && !t.Online)?waiting:count>0?online:idle; if(tray.Icon!=statusIcon)tray.Icon=statusIcon;
    }
    void Restore(){Show();WindowState=FormWindowState.Normal;Activate();}
    void Shutdown(){exiting=true;Close();}
    void Startup(bool value){
        using(var k=Registry.CurrentUser.CreateSubKey(run)){
            if(value)k.SetValue(StartupName,"\""+Application.ExecutablePath+"\" --tray");
            else k.DeleteValue(StartupName,false);
        }
    }
    App(){
        Icon=brand;Text="SSH 隧道助手 1.1.1  ·  绿色版";Font=normal;ClientSize=new Size(1020,590);BackColor=Color.FromArgb(244,247,251);
        StartPosition=FormStartPosition.CenterScreen;MaximizeBox=false;FormBorderStyle=FormBorderStyle.FixedSingle;
        LabelAt(this,"SSH 隧道助手",24,18,300,17);
        login.Text="登录 Windows 后启动到托盘";login.SetBounds(730,24,266,28);Controls.Add(login);
        Btn(this,"添加隧道",24,76,116,()=>Edit(null));
        toggle=Btn(this,"启动",150,76,90,()=>Toggle(Selected()),true);
        Btn(this,"编辑",250,76,90,()=>Edit(Selected()));
        Btn(this,"重新连接",350,76,114,()=>Selected().Start());
        Btn(this,"复制本地地址",474,76,142,()=>Clipboard.SetText("127.0.0.1:"+Selected().R.Local));
        Btn(this,"删除",626,76,84,()=>{var t=Selected();if(MessageBox.Show(this,"停止并删除 "+t.R.Name+"？",Text,MessageBoxButtons.YesNo)==DialogResult.Yes){t.Stop();items.Remove(t);Save();Reload();}});
        Btn(this,"打开日志",720,76,106,()=>{
            if(!File.Exists(logFile))throw new Exception("尚无日志。");
            Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"notepad.exe")){ArgumentList={logFile}});
        });
        Btn(this,"RSA 密钥管理",836,76,160,Keys);
        list.SetBounds(24,132,972,190);list.View=View.Details;list.FullRowSelect=true;list.MultiSelect=false;list.HideSelection=false;list.HeaderStyle=ColumnHeaderStyle.Nonclickable;
        string[] titles={"名称","连接状态","本地监听","SSH 主机","远端目标","自连"};
        int[] widths={135,215,150,176,164,80};
        for(int i=0;i<6;i++)list.Columns.Add(titles[i],widths[i]);
        list.SelectedIndexChanged+=(s,e)=>{if(list.SelectedIndices.Count>0)toggle.Text=Selected().Wanted?"停止":"启动";};
        list.DoubleClick+=(s,e)=>{if(list.SelectedIndices.Count>0)Edit(Selected());};Controls.Add(list);
        LabelAt(this,"运行日志",24,340,120,12);
        LabelAt(this,"启停会同步更改启动自连。关闭窗口后可从托盘恢复。",454,344,542);
        logs.SetBounds(24,382,972,182);logs.Multiline=true;logs.ReadOnly=true;logs.ScrollBars=ScrollBars.Vertical;logs.BackColor=Color.White;logs.ForeColor=ink;Controls.Add(logs);
        Directory.CreateDirectory(dir);
        bool first=!File.Exists(config);
        var rules=first?Array.Empty<Rule>():JsonSerializer.Deserialize<Rule[]>(File.ReadAllText(config),json);
        foreach(var r in rules)items.Add(new Tunnel(r,Log));
        if(first)Save();
        if(items.Count==0)logs.Text="欢迎使用 SSH 隧道助手。点击“添加隧道”填写连接信息，保存后点击“启动”，首次连接时请核对主机指纹。"+Environment.NewLine;
        login.Checked=Registry.GetValue(@"HKEY_CURRENT_USER\"+run,StartupName,null) as string=="\""+Application.ExecutablePath+"\" --tray";
        login.CheckedChanged+=(s,e)=>Startup(login.Checked);
        var menu=new ContextMenuStrip();
        menu.Opening+=(s,e)=>{
            e.Cancel=false;menu.Items.Clear();menu.Items.Add("打开主窗口",null,(a,b)=>Restore());
            foreach(var item in items){
                var t=item;
                menu.Items.Add((t.Wanted?"停止 ":"启动 ")+t.R.Name+" · "+t.State,null,(a,b)=>Toggle(t));
            }
            menu.Items.Add("退出并停止隧道",null,(a,b)=>Shutdown());
        };
        tray.ContextMenuStrip=menu;tray.DoubleClick+=(s,e)=>Restore();
        var handle=Handle;Reload();tray.Visible=true;
        Resize+=(s,e)=>{if(WindowState==FormWindowState.Minimized)Hide();};
        FormClosing+=(s,e)=>{
            if(!exiting && e.CloseReason==CloseReason.UserClosing){e.Cancel=true;Hide();return;}
            foreach(var t in items)t.Stop();tray.Dispose();
        };
        foreach(var t in items)if(t.R.Auto)t.Start();
        UpdateRows();
        var timer=new System.Windows.Forms.Timer{Interval=1000};
        timer.Tick+=(s,e)=>{if(show.WaitOne(0))Restore();foreach(var t in items)t.Tick();UpdateRows();};
        timer.Start();
        Action wake=()=>{if(!exiting)BeginInvoke((Action)(()=>{foreach(var t in items)if(t.Wanted && t.Child==null)t.Due=DateTime.MinValue;}));};
        SystemEvents.PowerModeChanged+=(s,e)=>{if(e.Mode==PowerModes.Resume)wake();};
        NetworkChange.NetworkAvailabilityChanged+=(s,e)=>{if(e.IsAvailable)wake();};
    }
    [STAThread] static void Main(string[] args){
        if(Environment.GetEnvironmentVariable("SSHTUNNEL_PROMPT")=="1"){
            Application.EnableVisualStyles();
            AnswerHostPrompt(string.Join(" ",args));return;
        }
        bool created;
        using(show=new EventWaitHandle(false,EventResetMode.AutoReset,@"Local\SSHTunnelPortableShow110",out created)){
            if(!created){show.Set();return;}
            Application.SetHighDpiMode(HighDpiMode.DpiUnaware);Application.EnableVisualStyles();Application.SetCompatibleTextRenderingDefault(false);
            try{
                if(!File.Exists(Native.SSH)||!File.Exists(Path.Combine(AppContext.BaseDirectory,"OpenSSH","ssh-keygen.exe")))throw new Exception("缺少内置 OpenSSH，请完整解压绿色版 ZIP。");
                var f=new App();if(!args.Contains("--tray"))f.Show();f.FormClosed+=(s,e)=>Application.ExitThread();Application.Run();}
            catch(Exception e){MessageBox.Show(e.Message,"SSH 隧道助手");}
        }
    }
}





