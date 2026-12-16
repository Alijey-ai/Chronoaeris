# CHRONOAERIS 3.0 · Redistribution review

This license applies to original CHRONOAERIS source code and original project
documentation authored for CHRONOAERIS. The CHRONOAERIS brand assets, third-party
materials, and Microsoft runtime and SDK components are covered separately.
See LICENSE-INVENTORY.md and THIRD-PARTY-NOTICES.txt.

The tables and digests below refer to the archived SaveTrace rc.5 build. CHRONOAERIS rc.8 retains the same source license scope. Its own local package includes a newly generated sbom.cdx.json and SHA256.txt. The [brand notice](BRAND.md) describes the authorized use of the artwork. This review grants no rights to ship the runtime.

Windows x64 · Internal review · 15 December 2026

[Version française](#revue-de-redistribution) · [Components](docs/rc5/components.csv) · [Notice index](docs/rc5/notice-sections.csv) · [SBOM](docs/rc5/sbom.cdx.json)

## Source, brand and executable

[LICENSE](LICENSE) applies MIT to original CHRONOAERIS source code and original project documentation. The source review found no explicit third-party PackageReference or separately vendored third-party source dependency. The framework is a build and runtime input. The CHRONOAERIS logo, emblem, header, splash, icon, banner and branded screenshots have a separate scope. The owner authorized inclusion in the public source project. See [brand scope](BRAND.md) before any further use. Third-party copyright and runtime terms are preserved in [THIRD-PARTY-NOTICES.txt](THIRD-PARTY-NOTICES.txt).

The application is an unsigned, self-contained desktop program. The object code is eligible for redistribution **subject to conditions**. The present internal evaluation notice and a ZIP containing attribution files do not establish agreement by outside recipients. Do not distribute externally until the distributor has documented rights, accepted the obligations, and established how equivalent protective terms will bind recipients. This is an engineering inventory. It does not certify that the distributor has satisfied those conditions.

## Exact Windows payload

The SBOM and component inventory record the archived internal qualification package. Preserve the historical license classification and digests with that evidence. Generate a new SBOM for any future distribution artifact, with the current license scope and the exact executable digest.

The [Microsoft Windows mapping](https://github.com/dotnet/core/blob/main/license-information-windows.md) assigns different licenses to individual files in the same NuGet packs. The manifest expression for a whole package is insufficient for these exceptions. The 253 inputs are listed individually in [components.csv](docs/rc5/components.csv) with version, origin, verification, upstream digest where available, actual build digest and applicable terms.

| Count | Inputs | Distribution requirements |
|---:|---|---|
| 243 | Other covered runtime and desktop files | MIT. Keep the copyright, permission and warranty text, including [runtime](licenses/runtime-MIT.txt) and [desktop](licenses/windowsdesktop-MIT.txt). Preserve all applicable upstream attributions. |
| 4 | Integrated single-file runtime host, PresentationNative_cor3.dll, vcruntime140_cor3.dll, wpfgfx_cor3.dll | [Microsoft .NET Library License](https://dotnet.microsoft.com/en-us/dotnet_library_license.htm), especially §3. Distribute as application components. Obtain protective terms from distributors and external end users. Address indemnity and its unmodified-code exception, preserve notices, avoid misleading Microsoft branding and keep the upstream code outside incompatible relicensing. |
| 1 | D3DCompiler_47_cor3.dll | [Windows SDK terms](https://learn.microsoft.com/en-us/legal/windows-sdk/license) and [desktop REDIST list](https://learn.microsoft.com/en-us/legal/windows-sdk/redist). Keep the object unmodified on Windows as part of a substantive classic desktop program. Confirm entitlement, downstream protection, application copyright, preservation of notices and indemnity. No standalone toolkit or alternate-platform distribution. |
| 4 | SaveTrace.dll, RecoverDesk.Core.dll and the two application JSON files | These entries describe the archived internal build. The MIT grant for original source also applies to qualifying application code. The packaged binary includes components with separate distribution conditions. |
| 1 | SaveTrace.r2r.dll | Composite compilation preserves the rights and restrictions of all incorporated inputs. The component inventory and notices accompany it. |

[WPF explains the renamed compiler](https://github.com/dotnet/wpf/blob/main/Documentation/redistributables.md). The pack file has a valid Microsoft signature, internal filename d3dcompiler_47.dll and version 10.0.26100.7705. Its SHA-256 matches the bundled input. The Windows SDK treatment applies to that file. The application itself is unsigned. Windows error reporting may include runtime crash information. Review the [Microsoft privacy statement](https://privacy.microsoft.com/privacystatement) and supply required privacy information for any applicable collection.

## Evidence and notices

The SBOM names the **local rc.5 executable**. Its SHA-256 is `C68502CB5676B7BDCFBACB88575813D76F5C784CC92B281BCBA6243A10035167`. A separate build with PublicRelease enabled must carry its own SBOM and checksums. The 247 framework files come from Microsoft.NETCore.App.Runtime.win-x64 (169) and Microsoft.WindowsDesktop.App.Runtime.win-x64 (78), version 10.0.16. Of these, 21 match pack bytes and 226 match compiled ReadyToRun files and upstream assembly identities. The upstream host hash identifies the host before resource patching. Its final host input has its own digest. The application inputs, composite and host were independently compared with their build outputs.

The SDK 10.0.405, PowerShell and Crossgen2 are build tools. ILLink and ASP.NET Core cache packages are outside the shipped application. The .NET package signatures and the original x64 host package were checked. Word, Excel and AutoCAD are optional validation tools and are not shipped. No direct application PackageReference was found. [Tool and package inventory](docs/rc5/toolchain.csv).

The [notice index](docs/rc5/notice-sections.csv) points into seven preserved files. It indexes upstream disclosures, including optional and tooling components. A notice heading alone is not evidence of inclusion in the executable. Keep all texts intact. The [runtime notices](licenses/runtime-THIRD-PARTY-NOTICES.txt) include additional third-party conditions. The [SDK](licenses/dotnet-SDK-ThirdPartyNotices.txt) and [desktop SDK](licenses/WindowsDesktop-SDK-NOTICES.txt) texts are provided for reference.

The WindowsDesktop pack identifies source revision `70751fcf866e05a69b085a8d9e233b5da81aef80`. The following notices were obtained from that exact revision.

- [WPF source](https://github.com/dotnet/dotnet/blob/70751fcf866e05a69b085a8d9e233b5da81aef80/src/wpf/THIRD-PARTY-NOTICES.TXT) · [Preserved WPF text](licenses/wpf-THIRD-PARTY-NOTICES.txt). Includes zlib and the MIT notice for Json.NET.
- [Windows Forms source](https://github.com/dotnet/dotnet/blob/70751fcf866e05a69b085a8d9e233b5da81aef80/src/winforms/THIRD-PARTY-NOTICES.TXT) · [Preserved Windows Forms text](licenses/winforms-THIRD-PARTY-NOTICES.txt). Keep the Ookii.Dialogs attribution, redistribution conditions and disclaimer with the binary documentation.

## Revue de redistribution

Le fichier [LICENSE](LICENSE) applique MIT au code et à la documentation d’origine de CHRONOAERIS. Le logo officiel, ses déclinaisons et les captures portant la marque relèvent de droits distincts. Le propriétaire a autorisé leur inclusion dans cette préversion source. Voir [les conditions relatives aux visuels](BRAND.md). Les composants Microsoft et les éléments de tiers conservent leurs propres conditions.

- Les 243 entrées MIT nécessitent de conserver les textes de droit d’auteur et d’autorisation. Les notices de tiers restent jointes, y compris les mentions WPF et Windows Forms. Les 137 sections repérées couvrent aussi les outils et les mentions répétées.
- L’hôte autonome et trois bibliothèques natives relèvent de la [licence des bibliothèques .NET](https://dotnet.microsoft.com/en-us/dotnet_library_license.htm). Leur redistribution est conditionnée à l’intégration dans l’application, à l’acceptation de clauses protectrices par les destinataires et distributeurs et aux obligations d’indemnisation prévues par le texte. Préserver les mentions, les restrictions de marque et les conditions de licence des composants amont.
- Le compilateur graphique renommé relève des [conditions du SDK Windows](https://learn.microsoft.com/en-us/legal/windows-sdk/license). Le paquet contient le composant Microsoft intact, destiné à une application Windows classique. Vérifier le droit d’utilisation du SDK, le maintien des mentions légales, les conditions d’indemnisation et l’accord des destinataires. La signature du composant ne signe pas CHRONOAERIS.
- Les quatre entrées applicatives de l’inventaire proviennent du paquet interne contrôlé. L’autorisation MIT porte sur les contributions d’origine. L’image composite garde les conditions de ses constituants. Le [SBOM](docs/rc5/sbom.cdx.json) concerne le binaire local rc.5, et devra être régénéré pour tout autre binaire.

Le distributeur doit encore confirmer ses droits et organiser l’acceptation des clauses applicables. Conserver les notices ne démontre pas cette acceptation. Examiner les informations de confidentialité pertinentes, notamment les rapports d’erreur Windows. La diffusion publique reste suspendue.

## rc.8 scope

No runtime, executable, native crypto library or password extension ships in the source ZIP. The build uses the Windows Desktop reference for ProtectedData. Runtime servicing, .NET Library terms, the Windows SDK mapping and the unmodified D3D redistributable still require separate confirmation before any binary publication. The Windows host supplies DPAPI. The project accepts no distribution or indemnification terms for downstream users. See [source packaging](scripts/New-SourcePackage.ps1).

## rc.9 source scope

Original code and documentation remain MIT. The reader uses platform compression, without a new third-party dependency. Preserve separate rights in BRAND.md and the upstream notices. Windows redistribution remains pending. The rc.5 component list is historical. Use the generated SBOM for a specific internal build.
