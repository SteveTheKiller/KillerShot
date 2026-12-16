using System.Security.Cryptography;

namespace KillerShot.Services;

/// <summary>
/// Linux's stand-in for DPAPI: a library key is sealed with AES-GCM under a wrap key the desktop's
/// keyring holds (SecretStore). The sealed file names its wrap key, so it opens with that key and
/// no other, and anything wrong with it (an unknown layout, a missing or locked keyring, a key
/// that does not match) is a CryptographicException, exactly as an unreadable DPAPI blob is.
/// Layout: "KSL1", the 16-byte wrap id, the 12-byte nonce, the 16-byte tag, then the sealed key.
///
/// The keyring is optional. With none running, a new library gets no key at all and is a plain
/// database, as Killendar's and KillerNotes' are until a password is set; its key file is the
/// four bytes "KSL0", which hold no secret and only mark the library as opening unkeyed.
/// </summary>
internal static partial class CaptureLibrary
{
    private static ReadOnlySpan<byte> SealMagic => "KSL1"u8;
    private static ReadOnlySpan<byte> PlainMagic => "KSL0"u8;
    private const int WrapIdBytes = 16, NonceBytes = 12, TagBytes = 16;

    /// <summary>The key a new or password-free library gets: a random key held by the keyring
    /// when one answers, otherwise none, which leaves the library unencrypted.</summary>
    private static string NewAccountKey()
    {
        try { SecretStore.Current(); }
        catch (CryptographicException) { return ""; }
        return NewRawKey();
    }

    private static byte[] SealWithKeyring(byte[] plain, byte[] context)
    {
        if (plain.Length == 0) return PlainMagic.ToArray();
        var (wrapId, key) = SecretStore.Current();
        byte[] blob = new byte[SealMagic.Length + WrapIdBytes + NonceBytes + TagBytes + plain.Length];
        SealMagic.CopyTo(blob);
        Convert.FromHexString(wrapId).CopyTo(blob, SealMagic.Length);
        var nonce = blob.AsSpan(SealMagic.Length + WrapIdBytes, NonceBytes);
        RandomNumberGenerator.Fill(nonce);
        using var aes = new AesGcm(key, TagBytes);
        aes.Encrypt(nonce, plain, blob.AsSpan(SealMagic.Length + WrapIdBytes + NonceBytes + TagBytes),
            blob.AsSpan(SealMagic.Length + WrapIdBytes + NonceBytes, TagBytes), context);
        return blob;
    }

    private static byte[] UnsealWithKeyring(byte[] blob, byte[] context)
    {
        if (blob.AsSpan().SequenceEqual(PlainMagic)) return [];
        int header = SealMagic.Length + WrapIdBytes + NonceBytes + TagBytes;
        if (blob.Length < header || !blob.AsSpan(0, SealMagic.Length).SequenceEqual(SealMagic))
            throw new CryptographicException("This library key was not sealed on Linux.");
        string wrapId = Convert.ToHexString(blob, SealMagic.Length, WrapIdBytes);
        byte[] plain = new byte[blob.Length - header];
        byte[] wrapKey;
        // The library was sealed by a keyring that is not answering now. The raw D-Bus text
        // means nothing to anyone, so the lock screen says what to start instead.
        try { wrapKey = SecretStore.Find(wrapId); }
        catch (CryptographicException error) { throw new CryptographicException(Loc("Str_Lib_KeyringUnavailable"), error); }
        using var aes = new AesGcm(wrapKey, TagBytes);
        aes.Decrypt(blob.AsSpan(SealMagic.Length + WrapIdBytes, NonceBytes), blob.AsSpan(header),
            blob.AsSpan(SealMagic.Length + WrapIdBytes + NonceBytes, TagBytes), plain, context);
        return plain;
    }
}
