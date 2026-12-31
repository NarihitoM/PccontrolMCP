$ErrorActionPreference = "Stop"
$assemblies = @(
  "System.Core", "Microsoft.CSharp", "System.Drawing", "System.Windows.Forms", "System.Management",
  "System.Web.Extensions", "WindowsBase", "UIAutomationClient", "UIAutomationTypes"
)
$references = foreach ($name in $assemblies) { [System.Reflection.Assembly]::LoadWithPartialName($name).Location }
$sources = @(Get-ChildItem -Path $PSScriptRoot -Filter "*.cs" | Sort-Object Name)
$cameraSource = Join-Path $PSScriptRoot "camera\Camera.cs"

$sha = [System.Security.Cryptography.SHA256]::Create()
$text = (@($sources.FullName) + $cameraSource | ForEach-Object { [System.IO.File]::ReadAllText($_) }) -join "|"
$hash = -join ($sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($text))[0..7] | ForEach-Object { $_.ToString("x2") })
$cacheDir = Join-Path $env:LOCALAPPDATA "pc-mcp"
$assembly = Join-Path $cacheDir "bridge-$hash.dll"
$cameraAssembly = Join-Path $cacheDir "camera-$hash.dll"

if (Test-Path -LiteralPath $assembly) {
  Add-Type -Path $assembly
} else {
  [void](New-Item -ItemType Directory -Force -Path $cacheDir)
  Get-ChildItem -Path $cacheDir -Filter "*-*.dll" | Remove-Item -Force -ErrorAction SilentlyContinue
  Add-Type -Path $sources.FullName -ReferencedAssemblies $references -OutputAssembly $assembly
  Add-Type -Path $assembly
}

try {
  if (-not (Test-Path -LiteralPath $cameraAssembly)) {
    $cameraReferences = @($assembly)
    $cameraReferences += foreach ($name in "System", "System.Core", "System.Drawing", "System.Runtime", "System.Runtime.InteropServices.WindowsRuntime") {
      [System.Reflection.Assembly]::LoadWithPartialName($name).Location
    }
    $cameraReferences += foreach ($name in "Foundation", "Media", "Devices", "Graphics", "Storage") {
      "$env:windir\System32\WinMetadata\Windows.$name.winmd"
    }
    $parameters = New-Object System.CodeDom.Compiler.CompilerParameters
    $parameters.OutputAssembly = $cameraAssembly
    $parameters.CompilerOptions = ($cameraReferences | ForEach-Object { "/r:`"$_`"" }) -join " "
    Add-Type -Path $cameraSource -CompilerParameters $parameters
  }
  Add-Type -Path $cameraAssembly
  [PcCamera]::Register()
} catch {
  [PcBridge]::DisableCamera($_.Exception.Message)
}
[PcBridge]::Run()
