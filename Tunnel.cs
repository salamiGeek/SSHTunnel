using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using System.Collections.Concurrent;

public class Rule {
    public string Name="", Host="", User="", Target="127.0.0.1", Key="";
    public int Local=0, Remote=0, Port=0;
    public bool Auto=false, Retry=true;
    public void Validate(){
        if(Port<0 || Port>65535 || !Regex.IsMatch(User,@"\A[a-zA-Z0-9_.-]*\z") || User.StartsWith("-") || (User!="" && Host.Contains("@")) || String.IsNullOrWhiteSpace(Name) || !Regex.IsMatch(Host,@"^([a-zA-Z0-9_][\w.-]*@)?[a-zA-Z0-9_][a-zA-Z0-9_.-]*$") ||
           !Regex.IsMatch(Target,@"^[a-zA-Z0-9_][a-zA-Z0-9_.-]*$") || Local<1 || Local>65535 || Remote<1 || Remote>65535)
            throw new Exception("请检查名称、SSH 别名、目标域名或 IPv4 地址和端口。");
        if(Key!="" && (!File.Exists(Key) || Key.Contains("\"") || Key.EndsWith(".pub",StringComparison.OrdinalIgnoreCase)))
            throw new Exception("请选择有效的私钥文件，或留空沿用 SSH 配置。");
    }
    public string Args(){
        Validate();
        return "-N -T -o BatchMode=no -o StrictHostKeyChecking=ask -o PreferredAuthentications=publickey -o PasswordAuthentication=no -o KbdInteractiveAuthentication=no -o FingerprintHash=sha256 -o NumberOfPasswordPrompts=1 -o ServerAliveInterval=15 -o ServerAliveCountMax=3 -o ConnectTimeout=10 -o ExitOnForwardFailure=yes -o ControlMaster=no -o ControlPath=none -o ForkAfterAuthentication=no "+
            LoginOptions()+"-L 127.0.0.1:"+Local+":"+Target+":"+Remote+" "+Host;
    }
    public string LoginOptions(){
        Validate();
        return (Port==0?"":"-p "+Port+" ")+(User==""?"":"-l "+User+" ")+
            (Key==""?"":"-i \""+Key+"\" -o IdentitiesOnly=yes ");
    }
}
public static class Native {
    public static string SSH=Path.Combine(AppContext.BaseDirectory,"OpenSSH","ssh.exe");
    [DllImport("kernel32.dll")] static extern IntPtr CreateJobObject(IntPtr a,string b);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr h,int type,byte[] data,int size);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr h,IntPtr p);
    static IntPtr job;
    public static void Attach(Process p){
        if(job==IntPtr.Zero){
            var h=CreateJobObject(IntPtr.Zero,null);
            byte[] info=new byte[144]; info[17]=32;
            if(h==IntPtr.Zero || !SetInformationJobObject(h,9,info,info.Length)) throw new Exception("无法初始化进程管理。");
            job=h;
        }
        if(!AssignProcessToJobObject(job,p.Handle) && !p.HasExited) throw new Exception("无法管理 SSH 子进程。");
    }
    [DllImport("iphlpapi.dll")] static extern int GetExtendedTcpTable(IntPtr table,ref int size,bool order,int family,int kind,int reserved);
    public static int Owner(int port){
        int size=0;
        GetExtendedTcpTable(IntPtr.Zero,ref size,false,2,3,0);
        IntPtr table=Marshal.AllocHGlobal(size);
        try{
            if(GetExtendedTcpTable(table,ref size,false,2,3,0)!=0)return -1;
            for(int i=0;i<Marshal.ReadInt32(table);i++){
                int n=4+i*24, addr=Marshal.ReadInt32(table,n+4);
                if((addr==0 || addr==0x0100007f) && Marshal.ReadByte(table,n+8)*256+Marshal.ReadByte(table,n+9)==port)
                    return Marshal.ReadInt32(table,n+20);
            }
            return 0;
        }finally{Marshal.FreeHGlobal(table);}
    }
}
public class Tunnel {
    public Rule R;
    public Process Child;
    public bool Wanted;
    public string State="已停止";
    public int Retries;
    public DateTime Due,Since;
    public bool Online;
    int failures;
    Action<string> log;
    ConcurrentQueue<string> errors;
    public Tunnel(Rule rule,Action<string> logger){R=rule;log=logger;}
    void Set(string s){if(State!=s){State=s;log(R.Name+" · "+s);}}
    public void Stop(){
        Wanted=Online=false;
        if(Child!=null){
            if(!Child.HasExited){Child.Kill(true); Child.WaitForExit(2000);}
            Child.Dispose(); Child=null;
        }
        Set("已停止");
    }
    public void Start(){
        Stop(); Wanted=true; failures=Retries=0; Due=DateTime.MinValue; Tick();
    }
    void Fail(string error){
        Online=false;
        if(error!="")log(R.Name+" · "+error);
        if(Regex.IsMatch(error,"host key verification failed|REMOTE HOST IDENTIFICATION HAS CHANGED",RegexOptions.IgnoreCase)){
            Wanted=false;Set(error.Contains("HAS CHANGED")?"主机密钥变更，已阻止":"未信任主机，已停止");return;
        }
        if(Regex.IsMatch(error,"permission denied|invalid format|bad configuration|bad owner|no such identity|unknown option|unsupported option|bad permissions|too many authentication failures",RegexOptions.IgnoreCase)){
            Wanted=false;Set("请检查密钥或配置");return;
        }
        if(!R.Retry){Wanted=false;Set("连接已断开");return;}
        int[] waits={2,5,10,20,30,60};
        Due=DateTime.UtcNow.AddSeconds(waits[Math.Min(failures++,5)]);
        Retries++;Set("等待重连");
    }
    public void Tick(){
        if(!Wanted)return;
        var now=DateTime.UtcNow;
        if(Child==null){
            if(now<Due)return;
            int owner=Native.Owner(R.Local);
            if(owner!=0){
                if(!R.Retry)Wanted=false;
                Due=now.AddSeconds(5);Set(owner<0?"检查端口中":"等待端口释放 · PID "+owner);return;
            }
            try{
                var start=new ProcessStartInfo(Native.SSH,R.Args()){UseShellExecute=false,CreateNoWindow=true,RedirectStandardError=true,RedirectStandardInput=true};
                start.WorkingDirectory=AppContext.BaseDirectory;
                start.EnvironmentVariables["SSH_ASKPASS"]=@".\SSHTunnel.exe";
                start.EnvironmentVariables["SSH_ASKPASS_REQUIRE"]="force";
                start.EnvironmentVariables["SSHTUNNEL_PROMPT"]="1";
                start.EnvironmentVariables["DISPLAY"]=":0";
                var queue=errors=new ConcurrentQueue<string>();
                Child=new Process(){StartInfo=start};
                Child.ErrorDataReceived+=(o,e)=>{if(!String.IsNullOrEmpty(e.Data)){queue.Enqueue(e.Data);string discard;if(queue.Count>12)queue.TryDequeue(out discard);}};
                if(!Child.Start())throw new Exception("SSH 无法启动");
                Native.Attach(Child);Child.StandardInput.Close();Child.BeginErrorReadLine();
                Since=now;Set("正在连接");
            }catch(Exception e){
                try{if(Child!=null && !Child.HasExited)Child.Kill();}catch(InvalidOperationException){}
                if(Child!=null)Child.Dispose();Child=null;Wanted=false;Set("启动失败");log(e.Message);
            }
            return;
        }
        if(Child.HasExited){
            Child.WaitForExit();Child.Dispose();Child=null;
            Fail(String.Join(" | ",errors.ToArray()));return;
        }
        if(!Online){
            if(Native.Owner(R.Local)==Child.Id){Online=true;Since=now;Set("已连接");}
            else if((now-Since).TotalSeconds>180){Stop();Set("确认或连接超时");}
        }else if((now-Since).TotalSeconds>120)failures=0;
    }
}

