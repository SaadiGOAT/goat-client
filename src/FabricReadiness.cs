
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

internal static class FabricReadiness {
    const string Digest = "308142203B4FDCD31C98A757C3349AAAC19FF1BFFD66C1C03638B51D3EE2D4A7";
    sealed class Plan { public string game, loader, id, mainClass; public GameRepair.Artifact[] artifacts; }
    static readonly Regex SafeJar = new Regex(@"\A(?:org/ow2/asm|net/fabricmc)/[A-Za-z0-9.+/-]+\.jar\z");
    static readonly Regex Hash = new Regex(@"\A[0-9a-f]{64}\z");
    internal static Uri Source(GameRepair.Artifact item) {
        if(item==null || item.path==null || !item.path.StartsWith("libraries/",StringComparison.Ordinal)) throw new InvalidDataException("Unexpected Fabric path.");
        string relative=item.path.Substring("libraries/".Length);
        if(!SafeJar.IsMatch(relative) || relative.Contains("..") || relative.Contains("//") || !Hash.IsMatch(item.sha256??"") ||
           item.size<=0 || item.size>5*1024*1024 || item.url!="https://maven.fabricmc.net/"+relative) throw new InvalidDataException("Unexpected Fabric artifact.");
        return new Uri(item.url,UriKind.Absolute);
    }
    internal static GameRepair.Artifact[] Read(string root) {
        string file=Path.Combine(root,"preflight","fabric-1.21.11.json");
        var info=new FileInfo(file);
        if(!info.Exists || info.Length>64*1024 || (info.Attributes&FileAttributes.ReparsePoint)!=0) throw new IOException("Verified Fabric plan is missing or invalid.");
        byte[] bytes=File.ReadAllBytes(file);
        using(var sha=SHA256.Create()) if(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","")!=Digest) throw new InvalidDataException("Fabric setup plan failed verification.");
        var plan=new JavaScriptSerializer{MaxJsonLength=64*1024}.Deserialize<Plan>(Encoding.UTF8.GetString(bytes));
        if(plan==null || plan.game!="1.21.11" || plan.loader!="0.20.1" || plan.id!="fabric-loader-0.20.1-1.21.11" ||
           plan.mainClass!="net.fabricmc.loader.impl.launch.knot.KnotClient" || plan.artifacts==null || plan.artifacts.Length!=8) throw new InvalidDataException("Unexpected Fabric profile.");
        var seen=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var item in plan.artifacts){Source(item);if(!seen.Add(item.path))throw new InvalidDataException("Duplicate Fabric library.");}
        return plan.artifacts;
    }
}
