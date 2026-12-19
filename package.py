"""Package only the runtime files and notices for the public Windows release."""
from pathlib import Path
import hashlib, re, zipfile, xml.etree.ElementTree as ET
version=ET.parse("App/ExileAssist.csproj").findtext("./PropertyGroup/Version")
assert re.fullmatch(r"[0-9]+\.[0-9]+\.[0-9]+",version)
Path("version.txt").write_text(version)
files={name:Path("dist")/name for name in ["ExileAssist-F9.exe","OCR/tesseract55.dll","OCR/leptonica-1.87.0.dll"]}
files.update({str(f):f for f in sorted(Path("Notices").glob("*")) if f.is_file()})
files["START-HERE.txt"]=Path("START-HERE.txt")
files["Notices/Exile-Assist-MIT.txt"]=Path("LICENSE")
dest=f"Exile-Assist-{version}-Windows-x64.zip"
with zipfile.ZipFile(dest,"w",zipfile.ZIP_DEFLATED) as z:
    for name,path in files.items():
        z.write(path,name)
with zipfile.ZipFile(dest) as z:
    assert not z.testzip()
    assert all(z.read(n)==p.read_bytes() for n,p in files.items())
print(dest,hashlib.sha256(Path(dest).read_bytes()).hexdigest())
