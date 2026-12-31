# Windows PowerShell 5.1 and PowerShell 7. Only the project's publish folder is disposable.
$ErrorActionPreference = 'Stop'
$output = Join-Path $PSScriptRoot 'publish'
$project = Join-Path $PSScriptRoot 'src\TModCopy.App\TModCopy.App.csproj'

if (Test-Path -LiteralPath $output) {
    $dir = Get-Item -LiteralPath $output -Force
    if (-not $dir.PSIsContainer -or ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw 'Expected a regular project publish directory.'
    }
    $old = @(Get-ChildItem -LiteralPath $output -Force)
    if ($old | Where-Object { $_.PSIsContainer -or $_.Extension -in '.plr', '.tplr', '.bak' -or ($_.Attributes -band [IO.FileAttributes]::ReparsePoint) }) {
        throw 'Unexpected directory, link or save in publish. Move it out before publishing.'
    }
    foreach ($file in $old) { Remove-Item -LiteralPath $file.FullName -Force }
}

dotnet publish $project -c Release -r win-x64 --self-contained false --nologo `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:DebugType=None -p:DebugSymbols=false -o $output
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE" }

$files = @(Get-ChildItem -LiteralPath $output -Force)
if ($files.Count -ne 1 -or $files[0].Name -ne 'TModCopy.exe' -or $files[0].Length -le 0) {
    throw 'Expected only TModCopy.exe in publish.'
}
$files | Select-Object FullName, Length
