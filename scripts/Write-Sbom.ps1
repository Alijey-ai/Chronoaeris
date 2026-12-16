[CmdletBinding()]
param([Parameter(Mandatory)][string]$Inventory,[Parameter(Mandatory)][string]$Output,[Parameter(Mandatory)][string]$Hash)
$ErrorActionPreference='Stop'
if($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User') -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine')){throw 'Investigation'}
$root=Split-Path -Parent $PSScriptRoot
$version=([xml](Get-Content -Raw -LiteralPath (Join-Path $root 'Directory.Build.props'))).Project.PropertyGroup.Version
$entries=foreach($line in Get-Content -LiteralPath $Inventory){
    $path,$name,$package,$packageVersion=$line -split '\|',4
    if(!$name){$name=Split-Path -Leaf $path}
    $name=$name.Replace('\','/')
    if($name.Contains('..') -or $name.Contains(':') -or $name.StartsWith('/')){throw 'Invalid bundle entry'}
    $digest=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    $file=Split-Path $path -Leaf
    if($file -eq 'singlefilehost.exe'){ $name='singlefilehost.exe' }
    $entry=[ordered]@{type='file';'bom-ref'="bundle/$name";name=$name;hashes=@(@{alg='SHA-256';content=$digest})}
    if($path -match '(?i)[\\/](microsoft\.(?:netcore|windowsdesktop)\.app\.(?:runtime|host)\.win-x64)[\\/]([^\\/]+)[\\/]'){
        $entry.version=$Matches[2]
        $entry.group=$Matches[1].ToLowerInvariant()
    }
    if(!$entry.group -and $package -match '^Microsoft\.(NETCore|WindowsDesktop)\.App\.Runtime\.win-x64$' -and $packageVersion){
        $entry.group=$package.ToLowerInvariant()
        $entry.version=$packageVersion
    }
    if(!$entry.group){
        if($file -notin 'singlefilehost.exe','Chronoaeris.dll','Chronoaeris.runtimeconfig.json','RecoverDesk.Core.dll','Chronoaeris.deps.json','Chronoaeris.r2r.dll'){throw "Unmapped bundle component $name"}
        $entry.version=$version
    }
    if($file -eq 'Chronoaeris.r2r.dll'){
        $entry.description='Composite ReadyToRun image of the managed inputs in this bundle. Retain the original framework notices.'
    }
    if($file -eq 'singlefilehost.exe'){ $entry.description='Application host patched with the product resources and integrated .NET runtime' }
    if($file -in 'singlefilehost.exe','coreclr.dll','PresentationNative_cor3.dll','wpfgfx_cor3.dll','vcruntime140_cor3.dll' -or $file -like 'Microsoft.DiaSymReader.Native.*.dll'){
        $entry.licenses=@(@{license=@{name='Microsoft .NET Library License';url='https://dotnet.microsoft.com/en-us/dotnet_library_license.htm'}})
    }elseif($file -eq 'D3DCompiler_47_cor3.dll'){
        $entry.licenses=@(@{license=@{name='Microsoft Windows SDK License';url='https://learn.microsoft.com/legal/windows-sdk/license'}})
    }elseif($entry.group){$entry.licenses=@(@{license=@{id='MIT'}})}
    elseif($file -eq 'Chronoaeris.r2r.dll'){
        $entry.licenses=@(@{license=@{name='Composite image - CHRONOAERIS internal evaluation and embedded framework terms per THIRD-PARTY.md'}})
    }else{
        $entry.licenses=@(@{license=@{name='CHRONOAERIS internal evaluation - see LICENSE'}})
    }
    $entry
}
if($entries.Count -lt 10 -or 'singlefilehost.exe' -notin $entries.name -or 'System.Private.CoreLib.dll' -notin $entries.name -or 'Chronoaeris.dll' -notin $entries.name){throw 'Incomplete inventory'}
if(@($entries.'bom-ref' | Sort-Object -Unique).Count -ne $entries.Count){throw 'Duplicate SBOM reference'}
foreach($entry in $entries){
    if(!$entry.licenses -or $entry.hashes[0].content -notmatch '^[a-f0-9]{64}$'){throw "Incomplete component $($entry.name)"}
}
$document=[ordered]@{
    bomFormat='CycloneDX';specVersion='1.6';version=1
    metadata=@{component=@{type='application';name='CHRONOAERIS';version=$version;'bom-ref'='Chronoaeris.exe';licenses=@(@{license=@{name='CHRONOAERIS internal evaluation and bundled third-party terms'}});hashes=@(@{alg='SHA-256';content=$Hash})}}
    components=@($entries|Sort-Object name)
}
$document | ConvertTo-Json -Depth 12 | Set-Content -LiteralPath (Join-Path $Output 'sbom.cdx.json') -Encoding utf8
$notices=New-Item -ItemType Directory -Force -Path (Join-Path $Output 'licenses')
Get-ChildItem -LiteralPath (Join-Path $root 'licenses') -File | Copy-Item -Destination $notices.FullName -Force
foreach($file in 'THIRD-PARTY.md','THIRD-PARTY-NOTICES.txt','LICENSE','LICENSE-INVENTORY.md','RELEASE-NOTES.md','RELEASE-NOTES.fr.md','PRIVACY.md','SECURITY.md','BRAND.md'){
    Copy-Item -LiteralPath (Join-Path $root $file) -Destination (Join-Path $Output $file) -Force
}
Copy-Item -LiteralPath (Join-Path $root 'docs/Encryption.md') -Destination (Join-Path $Output 'Encryption.md')
$brand=New-Item -ItemType Directory -Force -Path (Join-Path $Output 'docs/brand')
Copy-Item -LiteralPath (Join-Path $root 'docs/brand/Chronoaeris.png') -Destination $brand.FullName -Force
