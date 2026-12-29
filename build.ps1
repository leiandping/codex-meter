$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath $PSScriptRoot
try {
    $fx = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
    $refs = @(
        "/r:$fx\WPF\UIAutomationClient.dll",
        "/r:$fx\WPF\UIAutomationTypes.dll",
        "/r:$fx\WPF\WindowsBase.dll",
        "/r:$fx\WPF\PresentationCore.dll",
        "/r:$fx\WPF\PresentationFramework.dll",
        "/r:$fx\System.Xaml.dll",
        "/r:System.Web.Extensions.dll"
    )
    & "$fx\csc.exe" /nologo /optimize+ /codepage:65001 @refs /r:Microsoft.CSharp.dll /target:winexe /out:CodexMeter.exe Placement.cs Meters.cs Paint.cs Program.cs Follow.cs Hover.cs LinkWatcher.cs
    if ($LASTEXITCODE -ne 0) { throw "Build failed" }
} finally {
    Pop-Location
}
