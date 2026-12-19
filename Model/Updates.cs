using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ExileAssist;

public sealed record ReleaseAsset(Version Version,string Url,long Size,string Digest)
{
    public const string Repo="scream1ng/exile-assist";
    public const string Latest="https://api.github.com/repos/"+Repo+"/releases/latest";
    public const string Exe="ExileAssist-F9.exe";
    public static ReleaseAsset? Read(string json,Version current)
    {
        using var doc=JsonDocument.Parse(json);
        var root=doc.RootElement;
        var tag=root.GetProperty("tag_name").GetString()??"";
        if(root.GetProperty("draft").GetBoolean() || root.GetProperty("prerelease").GetBoolean()
            || !Regex.IsMatch(tag,@"^v[0-9]+\.[0-9]+\.[0-9]+\z") || !Version.TryParse(tag[1..],out var v)
            || v<=current)return null;
        string name=$"Exile-Assist-{v}-Windows-x64.zip";
        string url=$"https://github.com/{Repo}/releases/download/{tag}/{name}";
        var a=root.GetProperty("assets").EnumerateArray().Single(x=>x.GetProperty("name").GetString()==name);
        string digest=a.GetProperty("digest").GetString()??"";
        long size=a.GetProperty("size").GetInt64();
        if(a.GetProperty("browser_download_url").GetString()!=url || size is <=0 or >200_000_000 ||
            !Regex.IsMatch(digest,@"^sha256:[a-fA-F0-9]{64}\z"))throw new InvalidDataException();
        return new(v,url,size,digest[7..]);
    }
    public void Verify(Stream archive)
    {
        archive.Position=0;
        if(archive.Length!=Size || !Digest.Equals(Convert.ToHexString(SHA256.HashData(archive)),StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Release checksum mismatch");
        archive.Position=0;
    }
    public void Extract(Stream archive,string folder)
    {
        Verify(archive);
        using var zip=new ZipArchive(archive,ZipArchiveMode.Read,true);
        foreach(string file in new[]{Exe,"OCR/tesseract55.dll","OCR/leptonica-1.87.0.dll"})
        {
            var entry=zip.Entries.Single(e=>e.FullName==file);
            if(entry.Length is <=0 or >250_000_000)throw new InvalidDataException();
            string path=Path.Combine(folder,file);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var output=File.Open(path,FileMode.CreateNew,FileAccess.Write);
            using var input=entry.Open();
            input.CopyTo(output);
            if(output.Length!=entry.Length)throw new InvalidDataException();
        }
    }
}
