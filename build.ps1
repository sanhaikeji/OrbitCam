param([string]$Name = 'OrbitCam')
$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
    $refs = @('PresentationCore','PresentationFramework','WindowsBase') | ForEach-Object { "/r:$fx\WPF\$_.dll" }
    New-Item -ItemType Directory -Path output\desktop -Force | Out-Null
    & "$fx\csc.exe" /nologo /target:winexe /optimize+ /codepage:65001 /platform:x64 "/out:output\desktop\$Name.exe" /win32icon:src\images\eye.ico /r:System.Xaml.dll /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Web.Extensions.dll @refs src\Desktop.cs src\Usage.cs src\Projection.cs src\Skin.cs
    if ($LASTEXITCODE) { throw 'Build failed' }
} finally { Pop-Location }
