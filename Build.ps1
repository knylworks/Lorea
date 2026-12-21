param([switch]$TestLive)
$ErrorActionPreference = 'Stop'
Push-Location $PSScriptRoot
try {
    $fx = "$env:windir\Microsoft.NET\Framework64\v4.0.30319"
    $refs = @(
        'System.Runtime.dll', 'System.Runtime.WindowsRuntime.dll', 'System.Runtime.InteropServices.WindowsRuntime.dll',
        'WPF\UIAutomationClient.dll', 'WPF\UIAutomationTypes.dll', 'WPF\PresentationCore.dll', 'WPF\PresentationFramework.dll', 'WPF\WindowsBase.dll', 'System.Xaml.dll'
    ) | ForEach-Object { "/r:$fx\$_" }
    $refs += @('Foundation', 'Media', 'Storage', 'System', 'ApplicationModel') |
        ForEach-Object { "/r:$env:windir\System32\WinMetadata\Windows.$_.winmd" }
    $speech = Get-ChildItem "$env:windir\Microsoft.NET\assembly\GAC_MSIL\System.Speech" -Filter System.Speech.dll -Recurse |
        Select-Object -First 1 -ExpandProperty FullName
    if (!$speech) { throw 'Windows .NET Framework System.Speech is required.' }
    $target = @('/target:winexe', '/out:Lorea.exe')
    if ($TestLive) { $target = @('/target:exe', '/main:LiveTest', '/out:LiveTest.exe', 'LiveTest.cs') }
    & "$fx\csc.exe" /nologo @target /platform:x64 /optimize+ /r:System.Net.Http.dll /r:System.Web.Extensions.dll /r:Microsoft.CSharp.dll "/r:$speech" /win32icon:Lorea.ico @refs Lorea.cs Taskbar.cs Assistant.cs Freefall.cs Live.cs Session.cs Realtime.cs Planner.cs
    if ($LASTEXITCODE) { throw 'Lorea compilation failed.' }
} finally {
    Pop-Location
}
