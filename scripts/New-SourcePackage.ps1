# Offline source-only packaging. No uploading and no traversal of the working directory.
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Output,[string]$Commit='HEAD')
$ErrorActionPreference='Stop'
if($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User') -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine')){throw 'Investigation'}
$sha=git rev-parse --verify --end-of-options "$Commit^{commit}"
if($LASTEXITCODE -or $sha -notmatch '^[0-9a-f]{40}$'){throw 'Invalid source revision'}
$version=([xml](git show "$($sha):Directory.Build.props" | Out-String)).Project.PropertyGroup.Version
if($version -notmatch '^\d+\.\d+\.\d+(-rc\.\d+)?$'){throw 'Unexpected application version'}
$paths=@(git -c core.quotePath=false ls-tree -r --name-only $sha)
if($LASTEXITCODE -or !$paths.Count){throw 'Missing source tree'}
foreach($name in $paths){
    if($name -notin '.gitattributes','.gitignore','.github/CODEOWNERS','LICENSE','docs/rc5/sbom.cdx.json' -and
        $name -notmatch '\.(cs|csproj|md|manifest|png|svg|ico|slnx|ps1|props|xaml|yml|csv|txt)$'){throw "Unexpected source entry $name"}
    if($name -match '(^|/)(\.{1,2}|bin|obj|artifacts|logs|RecoverDesk-Vault[^/]*)/|[:\\]|(\.private|\.local)\.'){throw 'Unsafe archive path'}
}
foreach($doc in 'README.md','README.fr.md','LICENSE','SECURITY.md','PRIVACY.md','CONTRIBUTING.md','CHANGELOG.md','BRAND.md','THIRD-PARTY-NOTICES.txt','docs/Encryption.md','docs/Architecture.md','docs/Support.md','SUPPORT.fr.md','RELEASE-NOTES.md','RELEASE-NOTES.fr.md'){
    if($doc -cnotin $paths){throw "Missing $doc"}
    $body=git show "$($sha):$doc"|Out-String
    if(!$body.Trim()){throw "Empty $doc"}
    if($doc -match '^(README|RELEASE-NOTES)' -and !$body.Contains($version)){throw "Stale $doc"}
    if($doc -like '*.md'){
        foreach($match in [regex]::Matches($body,'\]\(([^)\s]+)\)')){
            $url=($match.Groups[1].Value -split '#')[0]
            if(!$url -or $url -match '^https?://'){continue}
            $base=[uri]("https://example.invalid/"+$doc)
            $local=([uri]::new($base,$url)).AbsolutePath.TrimStart('/')
            if($local -cnotin $paths){throw "Missing $local from $doc"}
        }
    }
}
if(Test-Path -LiteralPath $Output){throw 'Select a new package directory'}
$folder=[IO.Directory]::CreateDirectory($Output).FullName
$name="Chronoaeris-$version-source"
$zip=Join-Path $folder "$name.zip"
git archive --format=zip "--prefix=$name/" "--output=$zip" $sha
if($LASTEXITCODE){throw 'Archive failed'}
$hash=(Get-FileHash -LiteralPath $zip).Hash.ToLowerInvariant()
"$hash  $name.zip"|Set-Content -LiteralPath "$zip.sha256" -Encoding ascii
$archive=[IO.Compression.ZipFile]::OpenRead($zip)
try{
    $items=foreach($entry in $archive.Entries){
        if(!$entry.Name){continue}
        if(!$entry.FullName.StartsWith("$name/")){throw 'Invalid ZIP root'}
        $file=$entry.FullName.Substring($name.Length+1)
        if($file -cnotin $paths){throw 'Unexpected ZIP entry'}
        $stream=$entry.Open()
        try{$digest=[Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($stream)).ToLowerInvariant()}
        finally{$stream.Dispose()}
        if($file -cin 'THIRD-PARTY-NOTICES.txt','RELEASE-NOTES.md','RELEASE-NOTES.fr.md'){
            [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,(Join-Path $folder $file))
        }
        @{type='file';name=$file;'bom-ref'="file:$file";hashes=@(@{alg='SHA-256';content=$digest})}
    }
}finally{$archive.Dispose()}
if($items.Count -ne $paths.Count -or (Compare-Object -CaseSensitive $paths $items.name)){throw 'Source tree mismatch'}
$component=@{type='application';name='CHRONOAERIS';version=$version;'bom-ref'='chronoaeris-source'
    hashes=@(@{alg='SHA-256';content=$hash})
    externalReferences=@(@{type='vcs';url="https://github.com/Alijey-ai/Chronoaeris/tree/$sha"})
    description='Source ZIP only. MIT for original code and documentation. Artwork and third-party notices have separate terms. No runtime or executable.'}
$sbom=@{bomFormat='CycloneDX';specVersion='1.6';version=1;serialNumber="urn:uuid:$([guid]::NewGuid())"
    metadata=@{timestamp=[DateTime]::UtcNow.ToString('yyyy-MM-ddTHH:mm:ssZ');component=$component};components=@($items)}
$sbom|ConvertTo-Json -Depth 12|Set-Content (Join-Path $folder "$name.cdx.json") -Encoding utf8
if((Get-FileHash $zip).Hash -ne (Get-Content "$zip.sha256").Split(' ')[0]){throw 'Checksum mismatch'}
"$sha $($items.Count) source files $hash"
