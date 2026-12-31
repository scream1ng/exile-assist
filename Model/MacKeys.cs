using System.Text.RegularExpressions;
namespace ExileAssist;

// F keys control volume and media on a Mac, so the Mac app uses Command with the matching number.
// Only the drawn text changes. Windows text passes through untouched.
public static class MacKeys
{
    static readonly bool mac=OperatingSystem.IsMacOS();
    static readonly Regex key=new(@"\bF(2|3|4|5|6|7|9|10|11)\b",RegexOptions.Compiled);
    static readonly Dictionary<string,string> phrases=new(){
        ["Run ExileAssist-F9.exe to start the overlay again."]="Open Exile Assist to start the overlay again.",
        ["Exiled Exchange 2 can run /exit when you press F9."]="Another app may already use ⌘9.",
        ["Check for new releases every 6 hours"]="Not available on Mac yet",
        ["Automatic checks off"]="Updates",
        ["Manual checks available"]="Not available on Mac yet",
        ["Check for updates"]="Windows only"};
    public static string Local(string text)=>mac?phrases.GetValueOrDefault(text)??Keys(text):text;
    public static string Keys(string text)=>key.Replace(text,m=>"⌘"+m.Groups[1].Value switch{"2"=>"3","3"=>"8","10"=>"0","11"=>"-",var n=>n});
}
