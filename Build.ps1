$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
    $refs = @(
        'System.Runtime.dll', 'System.Runtime.WindowsRuntime.dll', 'System.Runtime.InteropServices.WindowsRuntime.dll',
        'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll', 'WPF\WindowsBase.dll', 'System.Xaml.dll'
    ) | ForEach-Object { "/r:$fx\$_" }
    $refs += @('Foundation', 'Media', 'Storage', 'System', 'ApplicationModel') |
        ForEach-Object { "/r:$env:windir\System32\WinMetadata\Windows.$_.winmd" }
    $speech = Get-ChildItem "$env:windir\Microsoft.NET\assembly\GAC_MSIL\System.Speech" -Filter System.Speech.dll -Recurse |
        Select-Object -First 1 -ExpandProperty FullName
    if (!$speech) { throw 'Windows .NET Framework System.Speech is required.' }
    & "$fx\csc.exe" /nologo /target:winexe /platform:x64 /optimize+ /r:Microsoft.CSharp.dll "/r:$speech" /win32icon:Lorea.ico @refs /out:Lorea.exe Lorea.cs Taskbar.cs Assistant.cs Freefall.cs
    if ($LASTEXITCODE) { throw 'Lorea compilation failed.' }
} finally {
    Pop-Location
}
