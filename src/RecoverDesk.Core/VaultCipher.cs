using System.Security.Cryptography;
using System.Text.Json;
using static System.Buffers.Binary.BinaryPrimitives;

namespace RecoverDesk.Core;

// Fixed header + sealed manifest + sealed 64 KiB frames, including a short final frame.
// The authenticated manifest binds the exact plaintext size and SHA-256.
internal sealed class VaultCipher : IDisposable
{
    internal const int Block = 65536, Tag = 16, Header = 56;
    private readonly byte[] _aad = new byte[Header+8];
    private readonly byte[] _nonce = new byte[12];
    private byte[] _buffer = [];
    private readonly AesGcm _aes;
    private uint _sequence;
    private static IOException Invalid() => new("Coffre altéré ou clé incorrecte / Vault authentication failed");

    internal static long StoredLength(long length, int manifest)
    {
        if (length <= 0 || length > (long)Block*(uint.MaxValue-1) || manifest is < 1 or > 131072)
            throw Invalid();
        return Header + manifest + Tag + length + ((length+Block-1)/Block)*Tag;
    }

    private VaultCipher(VaultKeys keys, byte[] header)
    {
        if (!header.AsSpan(0,8).SequenceEqual("CHRVLT02"u8)) throw Invalid();
        header.CopyTo(_aad,0);
        header.AsSpan(44,8).CopyTo(_nonce);
        Span<byte> key = stackalloc byte[32];
        try
        {
            HKDF.DeriveKey(HashAlgorithmName.SHA256, keys.Get(ReadInt32BigEndian(header.AsSpan(8))),
                key, header.AsSpan(12,32), "CHRONOAERIS/v2/entry"u8);
            _aes = new AesGcm(key, Tag);
        }
        finally { CryptographicOperations.ZeroMemory(key); }
    }

    public void Dispose()
    {
        _aes.Dispose();
        CryptographicOperations.ZeroMemory(_buffer);
    }

    private void Advance(int length)
    {
        WriteUInt32BigEndian(_nonce.AsSpan(8), _sequence);
        WriteUInt32BigEndian(_aad.AsSpan(Header), _sequence);
        WriteInt32BigEndian(_aad.AsSpan(Header+4), length);
        _sequence = checked(_sequence+1);
    }

    private void Seal(Stream output, ReadOnlySpan<byte> data)
    {
        Advance(data.Length);
        Span<byte> tag = stackalloc byte[Tag];
        if (_buffer.Length < data.Length) _buffer = new byte[_sequence==1 ? data.Length : Math.Max(Block,data.Length)];
        var cipher = _buffer.AsSpan(0,data.Length);
        _aes.Encrypt(_nonce, data, cipher, tag, _aad);
        output.Write(cipher);
        output.Write(tag);
    }

    public void Read(Stream input, Span<byte> data)
    {
        Advance(data.Length);
        Span<byte> tag = stackalloc byte[Tag];
        if (_buffer.Length < data.Length) _buffer = new byte[_sequence==1 ? data.Length : Math.Max(Block,data.Length)];
        var cipher = _buffer.AsSpan(0,data.Length);
        input.ReadExactly(cipher);
        input.ReadExactly(tag);
        try { _aes.Decrypt(_nonce, cipher, tag, data, _aad); }
        catch (CryptographicException) { throw Invalid(); }
    }

    public static void Write(Stream input, FileStream output, VaultKeys keys, byte[] manifest, VaultRecord record,
        CancellationToken token)
    {
        var header = new byte[Header];
        "CHRVLT02"u8.CopyTo(header);
        WriteInt32BigEndian(header.AsSpan(8), keys.Generation);
        RandomNumberGenerator.Fill(header.AsSpan(12,40));
        WriteInt32BigEndian(header.AsSpan(52), manifest.Length);
        using var writer = new VaultCipher(keys, header);
        output.Write(header);
        writer.Seal(output, manifest);
        byte[] plain = new byte[Block];
        try
        {
            for (long left = record.Length; left > 0; left -= Block)
            {
                token.ThrowIfCancellationRequested();
                var part = plain.AsSpan(0,(int)Math.Min(Block,left));
                input.ReadExactly(part);
                writer.Seal(output, part);
            }
            output.Flush(true);
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }

    public static VaultCipher Open(Stream input, VaultKeys keys, string id, out VaultRecord record)
    {
        byte[] header = new byte[Header];
        input.ReadExactly(header);
        int size = ReadInt32BigEndian(header.AsSpan(52));
        if (size is < 1 or > 131072) throw Invalid();
        var reader = new VaultCipher(keys, header);
        var data = new byte[size];
        try
        {
            reader.Read(input, data);
            record = JsonSerializer.Deserialize(data, CoreJson.Default.VaultRecord) ?? throw Invalid();
            if (record.Id != id || record.Hash is not {Length:64} || record.Format == null ||
                string.IsNullOrEmpty(record.Origin) || !Path.IsPathFullyQualified(record.Origin) ||
                record.SavedUtc.Kind != DateTimeKind.Utc || StoredLength(record.Length,size) != input.Length)
                throw Invalid();
            return reader;
        }
        catch (JsonException) { reader.Dispose(); throw Invalid(); }
        catch { reader.Dispose(); throw; }
        finally { CryptographicOperations.ZeroMemory(data); }
    }

    public void Restore(Stream input, Stream output, VaultRecord record, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] plain = new byte[Block];
        try
        {
            for (long left = record.Length; left > 0; left -= Block)
            {
                token.ThrowIfCancellationRequested();
                var part = plain.AsSpan(0,(int)Math.Min(Block,left));
                Read(input,part);
                hash.AppendData(part);
                output.Write(part);
            }
            if (input.Position != input.Length || Convert.ToHexString(hash.GetHashAndReset()) != record.Hash)
                throw Invalid();
        }
        finally { CryptographicOperations.ZeroMemory(plain); }
    }
}
