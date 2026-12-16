# Licensing review · 3.0.0-rc.5

[MIT](../LICENSE) covers the original code and documentation for CHRONOAERIS. See [brand scope](../BRAND.md) for source inclusion. The bundled executable remains internal. The brand master retains its original provenance metadata. See the [component inventory](../LICENSE-INVENTORY.md) and [consolidated notices](../THIRD-PARTY-NOTICES.txt).

The [Microsoft Windows license map](https://github.com/dotnet/core/blob/main/license-information-windows.md) identifies three groups.

- The integrated runtime, designated WPF native libraries and applicable symbol readers carry the [.NET Library License](https://dotnet.microsoft.com/en-us/dotnet_library_license.htm). Review the downstream conditions, notices and indemnification obligations with the distributor.
- Microsoft assigns D3DCompiler_47_cor3.dll to the [Windows SDK terms](https://learn.microsoft.com/en-us/legal/windows-sdk/license). The [Windows SDK redistribution list](https://learn.microsoft.com/en-us/legal/windows-sdk/redist) covers the classic desktop x64 d3dcompiler_47.dll. [WPF's upstream documentation](https://github.com/dotnet/wpf/blob/main/Documentation/redistributables.md) explicitly maps that name to the shipped _cor3 file. The actual runtime-pack file has a valid Microsoft signature, original filename d3dcompiler_47.dll and version 10.0.26100.7705. Its name is accounted for. Keep it unmodified inside the classic desktop application.
- Other covered components use MIT and applicable third-party notices. Keep all notices with the archive. Composite compilation does not replace upstream licensing obligations.

The archived qualification ZIP bundles the application notice and the runtime and SDK notices. The logo, Microsoft runtime and other upstream components retain separate rights. The current review supports internal qualification only.

Before external distribution, the distributor must arrange the required protective terms for recipients, address indemnification and applicable privacy information, retain upstream notices and avoid suggesting any Microsoft endorsement. Windows Error Reporting can involve runtime crash data. The original-code license does not establish acceptance of the runtime terms by external users. This engineering inventory does not itself establish copyright ownership or grant redistribution rights.
