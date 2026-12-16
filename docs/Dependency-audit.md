# Dependency inventory · Windows x64 · rc.5

The four projects use the .NET SDK and Windows Desktop framework. There are no explicit third-party PackageReference entries. NuGet's vulnerable-package listing with transitive dependencies returned no affected project packages. This check has limited scope for bundled frameworks.

SDK 10.0.405 and runtime 10.0.16 are the build inputs. Five cached Microsoft packages passed dotnet nuget verify --all. These include NETCore and WindowsDesktop runtime packs, Crossgen2, ILLink tooling and the ASP.NET Core runtime cache. The latter two are not enabled as application features. The CycloneDX 1.6 inventory records actual bundle inputs, including the patched host and the composite ReadyToRun image. A SHA-256 digest identifies the final executable.

Review the [Microsoft .NET 10 release list](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) and [published security fixes](https://github.com/dotnet/core/blob/main/release-notes/10.0/cve.md) before each distribution. The framework and native Windows components depend on servicing outside the application project's NuGet graph.

```powershell
dotnet restore RecoverDesk.slnx -p:NuGetAudit=true -p:NuGetAuditMode=all
dotnet package list --project RecoverDesk.slnx --vulnerable --include-transitive
./scripts/Publish.ps1 -PublicRelease
```

Run from a healthy workstation with a trusted SDK and NuGet.org configured. Inspect sbom.cdx.json and verify the archive manifest. This is a local audit. Hosted scanning and protection require verification on the eventual repository.

The local rc.5 inventory passed the [CycloneDX 1.6 JSON schema](https://github.com/CycloneDX/specification/tree/1.6/schema) with the matching JSF and SPDX references resolved locally. All 253 entries have unique references and license classifications. Of 247 framework inputs, 21 matched the source package byte for byte. For 226 ReadyToRun outputs the inventory digest matched the compiled file and the assembly identity matched the source package. The other six cover host, application, configuration and composite inputs. The Microsoft D3D compiler signature was valid. The application remains unsigned. Four upstream notice files matched their originals.

## rc.7 source delta

The four projects still declare no NuGet PackageReference. The core uses the Windows Desktop framework reference for ProtectedData. AES-GCM, HKDF, SHA-256 and random generation are platform APIs. Windows supplies DPAPI. The Windows build inventory is generated from the publish inputs and remains internal. Source packaging hashes each archived file independently of the executable. The NuGet audit does not cover all OS or bundled framework advisories.

The rc.8 changes introduce no external packages. The release CycloneDX describes the source ZIP. The separate self-contained runtime inventory remains internal.
