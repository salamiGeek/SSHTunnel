using System;
using System.Drawing;
using System.Windows.Forms;
using System.Text.RegularExpressions;
using System.Diagnostics;
using System.IO;
using System.Text;

partial class App {
    static Icon Picture(string name,int size) => new Icon(Path.Combine(AppContext.BaseDirectory,"icons",name+".ico"),size,size);
    static readonly Icon brand=Picture("Tunnel",32);
    readonly Icon online=Picture("Online",SystemInformation.SmallIconSize.Width),
        waiting=Picture("Waiting",SystemInformation.SmallIconSize.Width),
        error=Picture("Error",SystemInformation.SmallIconSize.Width),
        idle=Picture("Idle",SystemInformation.SmallIconSize.Width);
    static void AnswerHostPrompt(string prompt){
        string answer="no";
        var match=Regex.Match(prompt,@"\AThe authenticity of host '([^'\r\n]+)' can't be established\.\r?\n([\w-]+) key fingerprint is:? (SHA256:[A-Za-z0-9+/]{43})\.?\r?\n");
        if(match.Success && prompt.Contains("yes/no/[fingerprint]")){
            string address=match.Groups[1].Value;
            string fingerprint=match.Groups[3].Value;
            using(var f=Dialog("SSH 隧道助手   |   首次连接",355)){
                f.StartPosition=FormStartPosition.CenterScreen;
                f.TopMost=true;
                f.Icon=brand;
                f.Controls.Add(new PictureBox{Image=Picture("Tunnel",48).ToBitmap(),Left=24,Top=22,Width=48,Height=48});
                LabelAt(f,"确认服务器身份",86,27,450,15);
                LabelAt(f,address,24,87,532).AutoEllipsis=true;
                LabelAt(f,match.Groups[2].Value+"  主机密钥指纹",24,133,520);
                f.Controls.Add(new TextBox{Text=fingerprint,ReadOnly=true,BackColor=Color.White,Font=new Font("Consolas",11),Left=24,Top=166,Width=532});
                LabelAt(f,"请向服务器管理员核对以上指纹。确认一致后再信任，OpenSSH 会保存该主机密钥。若不一致，请取消连接。",24,211,532).Height=62;
                Btn(f,"复制指纹",24,288,106,()=>Clipboard.SetText(fingerprint));
                f.CancelButton=Btn(f,"取消",290,288,100,()=>f.DialogResult=DialogResult.Cancel);
                Btn(f,"信任并连接",402,288,154,()=>f.DialogResult=DialogResult.OK,true);
                f.Shown+=(s,e)=>((Button)f.CancelButton).Focus();
                if(f.ShowDialog()==DialogResult.OK)answer=fingerprint;
            }
        }
        using var stdout=Console.OpenStandardOutput();
        stdout.Write(Encoding.ASCII.GetBytes(answer+"\n"));
    }
}
