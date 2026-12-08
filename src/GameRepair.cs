using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

internal static class GameRepair {
    const string PlanHash = "A2FE604EB3604370B5662442000CC76AD76C646F2058AD773B8E76CFC809C6A2";
    internal sealed class Artifact { public string path, url, sha1, sha256; public long size; }
    sealed class Plan { public Artifact[] artifacts; }

    [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)]
    static extern SafeFileHandle CreateFile(string path, uint access, uint share, IntPtr security, uint mode, uint flags, IntPtr template);
    static void PinDirectory(string path, Stack<SafeFileHandle> handles) {
        // Open the directory entry itself. Omitting delete sharing pins it against rename.
        var handle=CreateFile(path, 0x80, 3, IntPtr.Zero, 3, 0x02200000, IntPtr.Zero);
        if(handle.IsInvalid){handle.Dispose();throw new IOException("Cannot pin directory: "+path);}
        handles.Push(handle);
        var attrs=File.GetAttributes(path);
        if((attrs&FileAttributes.Directory)==0 || (attrs&FileAttributes.ReparsePoint)!=0)
            throw new IOException("Expected an ordinary directory: "+path);
    }
    static void CheckLeaf(string path) {
        try { if((File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)
            throw new IOException("Invalid destination: "+path); }
        catch(FileNotFoundException){}
    }
    static bool Matches(Stream stream, Artifact item) {
        if(stream.Length!=item.size)return false;
        using(HashAlgorithm hash=String.IsNullOrEmpty(item.sha256)?(HashAlgorithm)SHA1.Create():SHA256.Create())return String.Equals(BitConverter.ToString(hash.ComputeHash(stream)).Replace("-",""),item.sha256??item.sha1,StringComparison.OrdinalIgnoreCase);
    }
    internal static Uri Source(string address) {
        Uri u;
        if(!Uri.TryCreate(address,UriKind.Absolute,out u)||u.Scheme!="https"||!u.IsDefaultPort||u.UserInfo!=""||u.Fragment!=""||
            !(u.Host=="piston-data.mojang.com"||u.Host=="piston-meta.mojang.com"||u.Host=="libraries.minecraft.net"||u.Host=="resources.download.minecraft.net"))
            throw new InvalidDataException("Unexpected artifact URL.");
        return u;
    }
    internal static void Run(string root,string profileRoot,string profileName,CancellationToken cancel,Action<int,int> progress) {
        if(profileName!="Survival"&&profileName!="Performance"&&profileName!="Practice")throw new InvalidDataException("Unknown profile.");
        byte[] bytes=File.ReadAllBytes(Path.Combine(root,"preflight","windows-x64.json"));
        using(var h=SHA256.Create())if(BitConverter.ToString(h.ComputeHash(bytes)).Replace("-","")!=PlanHash)throw new InvalidDataException("Untrusted game plan.");
        var vanilla=new JavaScriptSerializer{MaxJsonLength=8388608}.Deserialize<Plan>(Encoding.UTF8.GetString(bytes)).artifacts;
        var files=vanilla.Concat(FabricReadiness.Read(root)).ToArray();
        var scope=new Stack<SafeFileHandle>();
        try{
            string profiles=Path.Combine(profileRoot,"profiles"),profile=Path.Combine(profiles,profileName);
            PinDirectory(profileRoot,scope);PinDirectory(profiles,scope);PinDirectory(profile,scope);
            int done=0;
            foreach(var f in files){
                cancel.ThrowIfCancellationRequested();
                var uri=String.IsNullOrEmpty(f.sha256)?Source(f.url):FabricReadiness.Source(f);
                Stage(profile,f,cancel,delegate(Action<Stream> accept){
                    var req=(HttpWebRequest)WebRequest.Create(uri);req.AllowAutoRedirect=false;req.Timeout=30000;req.ReadWriteTimeout=30000;
                    using(cancel.Register(req.Abort)){
                        try{using(var response=(HttpWebResponse)req.GetResponse()){
                            if(response.StatusCode!=HttpStatusCode.OK)throw new IOException("Unexpected HTTP status.");
                            using(var input=response.GetResponseStream())accept(input);
                        }}catch(WebException){cancel.ThrowIfCancellationRequested();throw;}
                    }
                });
                if(progress!=null)progress(++done,files.Length);
            }
        }finally{while(scope.Count>0)scope.Pop().Dispose();}
    }
    internal static void Stage(string profile,Artifact f,CancellationToken token,Action<Action<Stream>> supply){
        var parts=f.path.Split('/');
        if(parts.Length<2 || !(parts[0]=="libraries"||parts[0]=="assets"||parts[0]=="versions"))throw new InvalidDataException("Unknown file area.");
        foreach(string part in parts)if(!System.Text.RegularExpressions.Regex.IsMatch(part,@"\A[A-Za-z0-9_+.-]+\z")||part.EndsWith(".")||
            System.Text.RegularExpressions.Regex.IsMatch(part,@"\A(CON|NUL|PRN|AUX|COM[1-9]|LPT[1-9])(\.|$)",System.Text.RegularExpressions.RegexOptions.IgnoreCase))
            throw new InvalidDataException("Invalid path.");
        if(f.size<0||!System.Text.RegularExpressions.Regex.IsMatch(f.sha1,@"\A[0-9a-fA-F]{40}\z"))throw new InvalidDataException("Invalid digest or size.");
        var dirs=new Stack<SafeFileHandle>();string temp=null;
        try{
            token.ThrowIfCancellationRequested();
            string dir=profile;PinDirectory(dir,dirs);
            for(int i=0;i<parts.Length-1;i++){dir=Path.Combine(dir,parts[i]);Directory.CreateDirectory(dir);PinDirectory(dir,dirs);}
            string path=Path.Combine(dir,parts[parts.Length-1]);CheckLeaf(path);
            if(File.Exists(path))using(var current=File.OpenRead(path))if(Matches(current,f))return;
            string next=Path.Combine(dir,".goat-"+Guid.NewGuid().ToString("N")+".part");
            using(var output=new FileStream(next,FileMode.CreateNew,FileAccess.ReadWrite,FileShare.None)){
                temp=next;
                supply(delegate(Stream input){
                    var buf=new byte[65536];int n;
                    while((n=input.Read(buf,0,buf.Length))>0){token.ThrowIfCancellationRequested();if(n>f.size-output.Length)throw new InvalidDataException("Excess data.");output.Write(buf,0,n);}
                });
                output.Flush(true);output.Position=0;
                if(!Matches(output,f))throw new InvalidDataException("Artifact verification failed.");
            }
            token.ThrowIfCancellationRequested();CheckLeaf(path);
            if(File.Exists(path))File.Replace(temp,path,null);else File.Move(temp,path);
            temp=null;
        }finally{try{if(temp!=null)File.Delete(temp);}finally{while(dirs.Count>0)dirs.Pop().Dispose();}}
    }
}