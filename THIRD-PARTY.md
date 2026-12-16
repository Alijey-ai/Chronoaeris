# Third-party terms · Windows x64

The self-contained application includes the .NET runtime and WPF. Review the [Windows license map](https://github.com/dotnet/core/blob/main/license-information-windows.md), the individual notices in `licenses/` and the generated CycloneDX inventory beside the executable. The license of application sources is independent of third-party binary licenses.

| Included component | Applicable terms |
|---|---|
| CoreCLR, runtime in the single-file host, PresentationNative_cor3, vcruntime140_cor3, wpfgfx_cor3 and applicable native symbol readers | [Microsoft .NET Library License](https://dotnet.microsoft.com/en-us/dotnet_library_license.htm) |
| D3DCompiler_47_cor3 | [Microsoft Windows SDK license](https://learn.microsoft.com/en-us/legal/windows-sdk/license) |
| Remaining .NET components covered by the Microsoft map | MIT notices and third-party terms in `licenses/` |

The two runtime NuGet archives are Microsoft.NETCore.App.Runtime.win-x64 and Microsoft.WindowsDesktop.App.Runtime.win-x64. The release inventory is generated from the SDK's actual bundle inputs and the executable digest. The overall executable includes its host. The component inventory records the scope of the internal validation build. The separate MIT grant applies to original CHRONOAERIS code and documentation. A composite image retains its inputs’ terms. No proprietary CAD reader, Office runtime, external inference or standalone forensic utility is bundled.

The SDK notice is included for reference. This is a local evaluation build. The [WPF redistribution note](https://github.com/dotnet/wpf/blob/main/Documentation/redistributables.md) identifies the renamed D3D compiler. Keep the Microsoft binary unmodified and limited to the desktop application. Review downstream terms, notices, indemnification and application rights with the distributor before any release. The Windows runtime may participate in Windows Error Reporting. See the [Microsoft privacy statement](https://privacy.microsoft.com/privacystatement). No blanket MIT grant or signing claim.

See the [release inventory](LICENSE-INVENTORY.md) for the 253 inputs, seven preserved upstream notice files and the conditions for each license category. [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt) collects all seven texts. The WPF and Windows Forms notices correspond to the source revision recorded by the WindowsDesktop package.
