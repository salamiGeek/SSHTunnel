using System;
using System.IO;
using System.Runtime.InteropServices;
using System.ComponentModel;
public class ShellResources {
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern IntPtr BeginUpdateResource(string file,bool clear);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool UpdateResource(IntPtr h,IntPtr type,IntPtr name,ushort lang,byte[] data,uint size);
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern bool EndUpdateResource(IntPtr h,bool discard);
    static void Put(IntPtr h,int type,int id,byte[] data){
        if(!UpdateResource(h,(IntPtr)type,(IntPtr)id,0,data,(uint)data.Length))throw new Win32Exception();
    }
    public static void Stamp(string path,string ico,string version){
        var h=BeginUpdateResource(path,false);
        if(h==IntPtr.Zero)throw new Win32Exception();
        bool failed=true;
        try {
            using var input=new BinaryReader(File.OpenRead(ico));
            using var stream=new MemoryStream();
            using var group=new BinaryWriter(stream);
            group.Write(input.ReadBytes(4));
            ushort count=input.ReadUInt16();group.Write(count);
            for(ushort i=1;i<=count;i++){
                group.Write(input.ReadBytes(8));
                int size=input.ReadInt32(),offset=input.ReadInt32();
                group.Write(size);group.Write(i);
                var pos=input.BaseStream.Position;
                input.BaseStream.Position=offset;Put(h,3,i,input.ReadBytes(size));input.BaseStream.Position=pos;
            }
            Put(h,14,1,stream.ToArray());
            Put(h,16,1,File.ReadAllBytes(version));
            failed=false;
        }finally{if(!EndUpdateResource(h,failed))throw new Win32Exception();}
    }
}
