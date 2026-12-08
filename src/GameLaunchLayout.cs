
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;

internal static class GameLaunchLayout {
    const string VanillaDigest = "A2FE604EB3604370B5662442000CC76AD76C646F2058AD773B8E76CFC809C6A2";
    const string GameJar = "versions/1.21.11/1.21.11.jar";
    static readonly HashSet<string> NativeNames=new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
        "jtracy-jni-windows.dll","freetype.dll","glfw.dll","jemalloc.dll","OpenAL.dll","lwjgl_opengl.dll","lwjgl_stb.dll","lwjgl_tinyfd.dll","lwjgl.dll"
    };
    sealed class Plan { public GameRepair.Artifact[] artifacts; }
    internal static string Check(string root,string profile,CancellationToken token,bool stage=false) {
        string lockFile=Path.Combine(root,"preflight","windows-x64.json");
        var info=new FileInfo(lockFile);
        if(!info.Exists || info.Length>8388608)throw new InvalidDataException("Minecraft lock missing or oversized.");
        byte[] bytes=File.ReadAllBytes(lockFile);
        using(var sha=SHA256.Create())if(Hex(sha.ComputeHash(bytes))!=VanillaDigest)throw new InvalidDataException("Minecraft lock did not match this build.");
        var plan=new JavaScriptSerializer{MaxJsonLength=8388608}.Deserialize<Plan>(Encoding.UTF8.GetString(bytes));
        var baseJars=plan.artifacts.Where(x=>x.path.StartsWith("libraries/",StringComparison.Ordinal)&&x.path.EndsWith(".jar",StringComparison.Ordinal)).ToArray();
        var fabric=FabricReadiness.Read(root);
        string[] classPath=fabric.Concat(baseJars).Select(x=>CheckedPath(profile,x.path)).Concat(new[]{CheckedPath(profile,GameJar)}).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if(classPath.Any(p=>!File.Exists(p))) {
            if(stage)throw new InvalidDataException("Game or Fabric files are still missing after repair.");
            return "Launch layout: incomplete classpath. Repair game and Fabric files first.";
        }
        var archiveItems=baseJars.Where(x=>x.path.EndsWith("-natives-windows.jar",StringComparison.Ordinal)).ToArray();
        if(archiveItems.Length!=NativeNames.Count)throw new InvalidDataException("Unexpected Windows archive count.");
        var matched=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int missing=0,verified=0;
        string natives=CheckedPath(profile,"natives/windows-x64/1.21.11");
        foreach(var item in archiveItems) {
            token.ThrowIfCancellationRequested();
            using(var jar=File.OpenRead(CheckedPath(profile,item.path))) {
                using(var hash=SHA1.Create())if(jar.Length!=item.size||!String.Equals(Hex(hash.ComputeHash(jar)),item.sha1,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("A Windows native archive failed verification.");
                jar.Position=0;
                using(var zip=new ZipArchive(jar,ZipArchiveMode.Read,true)) {
                    var entries=zip.Entries.Where(z=>NativeNames.Contains(z.Name)&&(z.FullName=="jtracy-jni-windows.dll"||z.FullName.StartsWith("windows/x64/org/lwjgl/",StringComparison.Ordinal))).ToArray();
                    if(entries.Length!=1||entries[0].Length<=0||entries[0].Length>5*1024*1024||!matched.Add(entries[0].Name))throw new InvalidDataException("Invalid native library entry.");
                    var entry=entries[0];string dst=CheckedPath(natives,entry.Name);
                    if(!File.Exists(dst)){
                        if(!stage){missing++;continue;}
                        Directory.CreateDirectory(natives);
                        StageNative(natives,dst,entry,token);
                    }
                    using(var expected=entry.Open())using(var actual=File.OpenRead(dst))using(var sha=SHA256.Create()) {
                        if(actual.Length!=entry.Length||Hex(sha.ComputeHash(expected))!=Hex(sha.ComputeHash(actual)))throw new InvalidDataException("An extracted native file failed verification.");
                        verified++;
                    }
                }
            }
        }
        return "Fabric launch layout: "+classPath.Length+" classpath files, "+verified+" Windows libraries verified, "+missing+" not staged. Account verification still required.";
    }
    static void StageNative(string folder,string dst,ZipArchiveEntry entry,CancellationToken token) {
        CheckLink(folder);
        CheckLink(dst);
        var temp=CheckedPath(folder,"goat-"+Guid.NewGuid().ToString("N")+".tmp");
        try {
            using(var input=entry.Open())
            using(var output=new FileStream(temp,FileMode.CreateNew,FileAccess.Write,FileShare.None)) {
                var buffer=new byte[32768];long copied=0;int n;
                while((n=input.Read(buffer,0,buffer.Length))!=0) {
                    token.ThrowIfCancellationRequested();
                    copied+=n;
                    if(copied>entry.Length)throw new InvalidDataException("Native extraction exceeded declared size.");
                    output.Write(buffer,0,n);
                }
                if(copied!=entry.Length)throw new InvalidDataException("Native extraction was incomplete.");
                output.Flush(true);
            }
            token.ThrowIfCancellationRequested();
            CheckLink(folder);
            CheckLink(dst);
            // Same-directory atomic publish; never replace an existing DLL.
            File.Move(temp,dst);
        } finally { if(File.Exists(temp))File.Delete(temp); }
    }
    static string CheckedPath(string root,string relative) {
        var p=root;
        CheckLink(p);
        foreach(string part in relative.Split('/')) {
            if(part.Length==0||part=="."||part==".."||part.IndexOfAny(new[]{'\\',':',';'})>=0)throw new InvalidDataException("Unexpected launch path.");
            p=Path.Combine(p,part);CheckLink(p);
        }
        return p;
    }
    static void CheckLink(string p) {
        try {if((File.GetAttributes(p)&FileAttributes.ReparsePoint)!=0)throw new IOException("Linked game paths are not supported.");}
        catch(FileNotFoundException){}catch(DirectoryNotFoundException){}
    }
    static string Hex(byte[] bytes){return BitConverter.ToString(bytes).Replace("-","");}
}
