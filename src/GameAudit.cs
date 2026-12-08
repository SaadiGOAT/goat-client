using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

static class GameAudit {
    static readonly Regex Relative = new Regex(@"\A(?:assets|libraries|versions)/[A-Za-z0-9_+./-]+\z");
    static readonly Regex Sha = new Regex(@"\A[0-9a-fA-F]{40}\z");
    static bool HasLink(string path) {
        try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }
    public static string Run(string root, string profile, System.Threading.CancellationToken token, out int pending) {
        pending = -1;
        string plan = Path.Combine(root, "preflight", "windows-x64.json");
        var info = new FileInfo(plan);
        if (!info.Exists) return "Game files: download plan not present.";
        if (info.Length > 8 * 1024 * 1024) throw new InvalidDataException("Game plan is too large.");
        var json = new JavaScriptSerializer { MaxJsonLength = 8 * 1024 * 1024 };
        var doc = json.Deserialize<Dictionary<string, object>>(File.ReadAllText(plan));
        if (!"1.21.11".Equals(doc["game"] as string)) throw new InvalidDataException("Unexpected game version.");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (HasLink(Path.GetDirectoryName(profile)) || HasLink(profile))
            throw new IOException("Linked profiles are not supported.");
        int found = 0, missing = 0, bad = 0;
        long bytes = 0;
        var vanilla=((IEnumerable)doc["artifacts"]).Cast<Dictionary<string,object>>();
        var fabric=FabricReadiness.Read(root).Select(f=>new Dictionary<string,object>{{"path",f.path},{"sha1",f.sha1},{"size",f.size},{"sha256",f.sha256}});
        foreach (Dictionary<string, object> file in vanilla.Concat(fabric)) {
            token.ThrowIfCancellationRequested();
            string rel = (string)file["path"], sha1 = (string)file["sha1"];
            string[] parts = rel.Split('/');
            long size = Convert.ToInt64(file["size"]);
            if (!Relative.IsMatch(rel) || !Sha.IsMatch(sha1) || size < 0 || !seen.Add(rel) || seen.Count > 20000)
                throw new InvalidDataException("Invalid or duplicate entry in the game plan.");
            string path = profile;
            foreach (string part in parts) {
                string stem = part.Split('.')[0].ToUpperInvariant();
                if (part.Length == 0 || part.EndsWith(".") || stem == "NUL" || stem == "CON" ||
                    stem == "PRN" || stem == "AUX" || Regex.IsMatch(stem, @"\A(?:COM|LPT)[1-9]\z"))
                    throw new InvalidDataException("Invalid path component in the game plan.");
                path = Path.Combine(path, part);
                if (HasLink(path)) throw new IOException("Linked game files are not supported.");
            }
            if (!File.Exists(path)) { missing++; bytes = checked(bytes + size); continue; }
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (HashAlgorithm hash = file.ContainsKey("sha256") ? (HashAlgorithm)SHA256.Create() : SHA1.Create()) {
                if (size != stream.Length || !(file.ContainsKey("sha256") ? (string)file["sha256"] : sha1).Equals(BitConverter.ToString(hash.ComputeHash(stream)).Replace("-", ""), StringComparison.OrdinalIgnoreCase)) {
                    bad++; bytes = checked(bytes + size);
                } else found++;
            }
        }
        pending = missing + bad;
        return String.Format("Minecraft + Fabric files: {0} verified, {1} missing, {2} damaged. Repair download: {3:N0} bytes. Nothing downloaded.", found, missing, bad, bytes);
    }
}