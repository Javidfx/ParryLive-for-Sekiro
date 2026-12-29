$ErrorActionPreference='Stop'
$base=Get-Content work\Portable.cs -Raw
$base=$base.Substring(0,$base.IndexOf('    async void Apply'))
$base=$base.Replace('class ParryLive','using System.Drawing.Drawing2D;'+[Environment]::NewLine+'class ParryLive')
$base=$base.Remove($base.IndexOf('    static readonly Color Ink'),$base.IndexOf('    [DllImport')-$base.IndexOf('    static readonly Color Ink'))
$base=$base.Replace('await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"OK",token);','try { await socket.CloseOutputAsync(WebSocketCloseStatus.NormalClosure,"OK",token); } catch(WebSocketException) {}')
$base + (Get-Content work\ui.cs -Raw) | Set-Content work\Live2.cs -Encoding utf8BOM
$resources=@('/resource:work\list.json,list.json','/resource:work\channels56.json,channels.json')
foreach($file in Get-ChildItem work\*.fxr | Where-Object Name -Match '^(Blood(228001|230001|230503|230505|230508|231001|231503|231505|231508|300002|300012|300022|303001|303013|303091|310171|310173|310181|310183|310391|600810|611400|611403|615040|615041|650301|650302|674020|695290|1003001|650690|650691|650692|7100030|7100040|7100042|650130|650131|650132|650133|650134|650135|650136|671100|671102|671103|671105|671106|7112020|7112030|7112420|7112450|7112460|7112471|7112481|7320901|7340501|696015|651000|651001|651002|651021|651025|651026|651060|675201)|Extra(220001|22050[235789]|220510|220605|222001|222505|229001|229500|229502|300001|300011|300021|300073|300240)|Extra3030[25]|Extra253001|Extra3020[01]|Normal20100[0-4]|[A-Za-z]+(252001|30202|30204))\.fxr$'){
    $resources+="/resource:work\$($file.Name),$($file.Name)"
}
& C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /optimize+ /win32icon:work\rainbow.ico /target:winexe /r:System.Web.Extensions.dll /r:System.Net.Http.dll /r:System.IO.Compression.dll /out:outputs\ParryLive.exe @resources work\Live2.cs
if($LASTEXITCODE){throw 'build'}












