namespace RecoverDesk.Core;

public enum DocumentKind { Unknown, AutoCad, Excel, Pdf, Word }
public enum RecoveryStatus { Recognized, Partial, Native, Suspect }

public sealed record Classification(DocumentKind Kind, RecoveryStatus Status, string? OutputExtension, string Detail)
{
    public bool CanCopy => OutputExtension is not null && Status is RecoveryStatus.Recognized or RecoveryStatus.Partial;
}

public sealed record Candidate(
    string Origin, string SourcePath, long Length, DateTime ModifiedUtc, DateTime CreatedUtc,
    Classification Format, string Source, string? Sha256, bool IsBackup, long DataOffset = 0, DateTime? SavedUtc = null)
{
    public string Name => Path.GetFileName(Origin);
    public bool InVault => DataOffset > 0;
    internal bool Encrypted => InVault && LocalPaths.Comparer.Equals(
        Path.GetFileName(Path.GetDirectoryName(SourcePath)),Vault.EncryptedName);
}

public sealed record ScanRoot(string Path, string Label, DocumentKind RecoveryContext = DocumentKind.Unknown,
    bool IsRecoveryFolder = false, bool Recursive = true);
public sealed record ScanProgress(int Inspected, int Found, int Skipped, TimeSpan Elapsed);
public sealed record ScanResult(IReadOnlyList<Candidate> Candidates, ScanProgress Progress, bool Cancelled, bool LimitReached);
public sealed record DocumentGroup(IReadOnlyList<Candidate> Versions)
{
    public Candidate Latest => Versions[0];
}
