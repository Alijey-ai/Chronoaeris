param([Parameter(Mandatory)][string]$Executable)
$ErrorActionPreference='Stop'
if ($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User') -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine')) { throw 'Investigation' }
$root=Split-Path -Parent $PSScriptRoot
$assets=Join-Path $root 'src/RecoverDesk.App/Assets'
$ico=Join-Path $assets 'RecoverDesk.ico'
$expected=@{
    "$root/docs/brand/SaveTrace.png"='7EDBDA076C1949BAEF8B1B604EF4F3CBB9066D583879544E13BAFA959C74386C'
    "$assets/Emblem.png"='BA3820B86D25EDD0B4191951489D8506EA60CB565920830B7F2B459EF5FA6AC4'
    "$assets/Header.png"='28EBFF12569B1DE207EC10E95C7B5C44DD3FFD36E427E779E29A3F52B7082364'
    "$assets/Splash.png"='A4A484C16640F9B7BEBB551541BD2FB0AE4A4020A0ADA1B8CF52CEA81095823C'
    $ico='0EBB8049CCEB07FC244057AC1BA0119E7BFD40C44F61133F5ED9C163264F0B01'
}
foreach($file in $expected.Keys){
    if((Get-FileHash -LiteralPath $file).Hash -ne $expected[$file]){throw "Brand resource mismatch: $file"}
}
if(!('SaveTraceIconCheck' -as [type])){
    Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Reflection.PortableExecutable;

public static class SaveTraceIconCheck
{
    public static void Verify(string exe, string path)
    {
        using var stream=File.OpenRead(exe);
        using var reader=new PEReader(stream);
        var resource=reader.PEHeaders.PEHeader.ResourceTableDirectory;
        var data=reader.GetSectionData(resource.RelativeVirtualAddress).GetContent(0,resource.Size).AsSpan();
        var ico=File.ReadAllBytes(path);
        int[] sizes={16,24,32,48,64,128,256};
        if(BitConverter.ToInt16(ico,4)!=sizes.Length) throw new InvalidDataException("ICO");
        for(int i=0;i<sizes.Length;i++)
        {
            int p=6+i*16;
            var png=ico.AsSpan(BitConverter.ToInt32(ico,p+12),BitConverter.ToInt32(ico,p+8));
            if(ico[p]!=sizes[i]%256 || data.IndexOf(png)<0)
                throw new InvalidDataException("Missing icon in executable: "+sizes[i]);
        }
    }
}
"@
}
[SaveTraceIconCheck]::Verify((Resolve-Path -LiteralPath $Executable).Path,$ico)
Write-Host 'SaveTrace brand master and seven native PE icon sizes verified.'
