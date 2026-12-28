param(
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [string]$OutputDir = (Join-Path $PSScriptRoot '..\Releases'),
    [string]$PackageDir
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$baseName = "LocalAchievements_v$Version"
$pextName = "$baseName.pext"
$output = (Resolve-Path -LiteralPath $OutputDir).Path
$pext = Join-Path $output $pextName
$zip = Join-Path $output "$baseName.zip"
$checksums = Join-Path $output "$baseName.sha256"
$dual = [version]$Version -ge [version]'1.4.2'

if ($PackageDir) {
    $source = (Resolve-Path -LiteralPath $PackageDir).Path
    $stage = Join-Path $output ([guid]::NewGuid().ToString('N'))
    [IO.Directory]::CreateDirectory($stage) | Out-Null
    $stagedPext = Join-Path $stage $pextName
    [IO.Compression.ZipFile]::CreateFromDirectory($source, $stagedPext)
    if ($dual) {
        $stagedZip = Join-Path $stage "$baseName.zip"
        $archive = [IO.Compression.ZipFile]::Open($stagedZip, 'Create')
        try {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $stagedPext, $pextName) | Out-Null
        } finally { $archive.Dispose() }
    }
} else {
    $stagedPext = $pext
    $stagedZip = $zip
}

$package = [IO.Compression.ZipFile]::OpenRead($stagedPext)
try {
    foreach ($name in 'extension.yaml','LocalAchievements.dll','LocalAchievements.LaunchBridge.exe','icon.png','Localization/en_US.xaml','Localization/es_ES.xaml','Localization/pt_BR.xaml') {
        $entries = @($package.Entries | Where-Object { $_.FullName.Replace('\','/') -ceq $name })
        if ($entries.Count -ne 1 -or !$entries[0].Length) { throw "Missing or ambiguous package entry: $name" }
    }
    $reader = [IO.StreamReader]::new($package.GetEntry('extension.yaml').Open())
    try { $manifest = $reader.ReadToEnd() } finally { $reader.Dispose() }
    if ($manifest -notmatch "(?m)^Version:\s*$([regex]::Escape($Version))\s*$") {
        throw "The packaged manifest does not match $Version."
    }
} finally { $package.Dispose() }

$pextHash = (Get-FileHash -LiteralPath $stagedPext -Algorithm SHA256).Hash.ToLowerInvariant()
$lines = @("$pextHash  $pextName")
$files = @($pext)
if ($dual) {
    $archive = [IO.Compression.ZipFile]::OpenRead($stagedZip)
    try {
        if ($archive.Entries.Count -ne 1 -or $archive.Entries[0].FullName -cne $pextName) {
            throw "The ZIP must contain only $pextName."
        }
        $stream = $archive.Entries[0].Open()
        try { $innerHash = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
        finally { $stream.Dispose() }
        if ($innerHash -ne $pextHash) { throw 'The ZIP contains a different PEXT.' }
    } finally { $archive.Dispose() }
    $zipHash = (Get-FileHash -LiteralPath $stagedZip -Algorithm SHA256).Hash.ToLowerInvariant()
    $lines += "$zipHash  $baseName.zip"
    $files += @($zip, $checksums)
}
if ($PackageDir) {
    if ($dual) {
        [IO.File]::WriteAllLines((Join-Path $stage "$baseName.sha256"), $lines, [Text.Encoding]::ASCII)
    }
    $installed = [Collections.Generic.Stack[string]]::new()
    try {
        foreach ($file in $files) {
            $candidate = Join-Path $stage ([IO.Path]::GetFileName($file))
            if ([IO.File]::Exists($file)) { [IO.File]::Replace($candidate, $file, "$candidate.bak") }
            else { [IO.File]::Move($candidate, $file) }
            $installed.Push($file)
        }
    } catch {
        while ($installed.Count) {
            $file = $installed.Pop()
            $candidate = Join-Path $stage ([IO.Path]::GetFileName($file))
            if ([IO.File]::Exists("$candidate.bak")) { [IO.File]::Replace("$candidate.bak", $file, $candidate) }
            else { [IO.File]::Move($file, $candidate) }
        }
        throw
    }
    foreach ($file in $files) {
        $candidate = Join-Path $stage ([IO.Path]::GetFileName($file))
        [IO.File]::Delete("$candidate.bak")
    }
    [IO.Directory]::Delete($stage)
} elseif ($dual -and (([IO.File]::ReadAllLines($checksums) -join "`n") -cne ($lines -join "`n"))) {
    throw 'The SHA-256 file does not match the release assets. Rebuild the package.'
}
[pscustomobject]@{ Files = $files; Hashes = $lines }
