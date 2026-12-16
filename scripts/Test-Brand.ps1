param([Parameter(Mandatory)][string]$Executable)
$ErrorActionPreference='Stop'
if ($env:SAVETRACE_INVESTIGATION -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','User') -or [Environment]::GetEnvironmentVariable('SAVETRACE_INVESTIGATION','Machine')) { throw 'Investigation' }
$root=Split-Path -Parent $PSScriptRoot
$assets=Join-Path $root 'src/RecoverDesk.App/Assets'
$ico=Join-Path $assets 'Chronoaeris.ico'
$expected=@{
    "$assets/SearchReliefDark.png"='041E2234DE7790AFA0DC7AC198C778B347C81CEA901B9EE39E0032081B19DE68'
    "$assets/SearchReliefLight.png"='E7B3A35CA17282F2DF7103CDFC53DFD049622458D26BE3485F30242F24401562'
    "$root/docs/brand/Chronoaeris.png"='57B69E565BC2F108519239F7C466C630796BC01582F7B886819470DBB2668871'
    "$assets/Emblem.png"='F89CF2D6702464DFC4EEF244B4F101322BC6BE3F8D872C4A995745EF30F7E23F'
    "$assets/Header.png"='137C515F2F871AE529B6398E0948359FCE19EF6ED4E9EB0999C12B3EB76F16FA'
    "$assets/Splash.png"='25E1A5BBAD698D4C5F4ABE391F24AF7A2DA766093CE127429B60F2DC650C9954'
    $ico='98C759AF692EC82A6E1FB3E91F4FB28197F13C3F105774D842BB30263D811B58'
}
foreach($file in $expected.Keys){
    if((Get-FileHash -LiteralPath $file).Hash -ne $expected[$file]){throw "Brand resource mismatch: $file"}
}
if(!('CHRONOAERISIconCheck' -as [type])){
    Add-Type -TypeDefinition @"
using System;
using System.IO;
using System.Reflection.PortableExecutable;

public static class CHRONOAERISIconCheck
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
[CHRONOAERISIconCheck]::Verify((Resolve-Path -LiteralPath $Executable).Path,$ico)
Write-Host 'CHRONOAERIS brand master and seven native PE icon sizes verified.'
