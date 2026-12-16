using System.Numerics;
using System.Security.Cryptography;

namespace VmsTerm.Core.Net;

/// <summary>
/// Prüfung von ssh-dss-Signaturen (DSA mit SHA-1, RFC 4253 Abschnitt 6.6).
/// Der SSH-Server von OpenVMS V7.3-2 hat nur einen DSA-Host-Schlüssel. SSH.NET kennt das Verfahren
/// nicht mehr, und die .NET-Laufzeit bietet DSA nicht auf jedem System an. Deshalb wird hier selbst gerechnet.
/// Es geht nur um das Prüfen mit dem öffentlichen Schlüssel, nicht um das Signieren.
/// </summary>
public sealed class DssPublicKey
{
    public const string Name = "ssh-dss";

    public BigInteger P { get; }
    public BigInteger Q { get; }
    public BigInteger G { get; }
    public BigInteger Y { get; }

    /// <summary>Der Schlüssel so, wie der Server ihn geschickt hat.</summary>
    public byte[] Blob { get; }

    public DssPublicKey(BigInteger p, BigInteger q, BigInteger g, BigInteger y, byte[] blob)
    {
        P = p; Q = q; G = g; Y = y; Blob = blob;
    }

    /// <summary>Liest einen Host-Schlüssel: string "ssh-dss", mpint p, q, g, y.</summary>
    public static DssPublicKey Parse(byte[] blob)
    {
        var r = new SshReader(blob);
        var name = r.ReadAscii();
        if (name != Name) throw new FormatException($"Kein {Name}-Schlüssel, sondern „{name}“.");
        var p = r.ReadMpint();
        var q = r.ReadMpint();
        var g = r.ReadMpint();
        var y = r.ReadMpint();
        if (p.Sign <= 0 || q.Sign <= 0 || g.Sign <= 0 || y.Sign <= 0)
            throw new FormatException("Ungültiger ssh-dss-Schlüssel.");
        return new DssPublicKey(p, q, g, y, blob);
    }

    public int KeyLength => (int)P.GetBitLength();

    /// <summary>
    /// Prüft eine Signatur über <paramref name="data"/>. <paramref name="signature"/> darf die nackten
    /// 40 Byte (r und s) sein oder die vollständige Form string "ssh-dss", string (r || s).
    /// </summary>
    public bool Verify(byte[] data, byte[] signature)
    {
        byte[] rs;
        try { rs = Unwrap(signature); }
        catch (FormatException) { return false; }
        if (rs.Length != 40) return false;

        var r = new BigInteger(rs.AsSpan(0, 20), isUnsigned: true, isBigEndian: true);
        var s = new BigInteger(rs.AsSpan(20, 20), isUnsigned: true, isBigEndian: true);
        if (r.Sign <= 0 || r >= Q || s.Sign <= 0 || s >= Q) return false;

        var hash = SHA1.HashData(data);
        var z = new BigInteger(hash, isUnsigned: true, isBigEndian: true);
        // Bei q mit weniger als 160 Bit zählen nur die vorderen Bits des Hashwerts (FIPS 186).
        int qBits = (int)Q.GetBitLength();
        if (qBits < 160) z >>= 160 - qBits;

        var w = BigInteger.ModPow(s, Q - 2, Q); // Q ist prim: s^-1 = s^(q-2) mod q
        var u1 = z * w % Q;
        var u2 = r * w % Q;
        var v = BigInteger.ModPow(G, u1, P) * BigInteger.ModPow(Y, u2, P) % P % Q;
        return v == r;
    }

    private static byte[] Unwrap(byte[] signature)
    {
        if (signature.Length == 40) return signature;
        var rd = new SshReader(signature);
        var name = rd.ReadAscii();
        if (name != Name) throw new FormatException("Falscher Signaturtyp: " + name);
        return rd.ReadBytes();
    }

    /// <summary>Liest die SSH-Grundtypen (RFC 4251 Abschnitt 5).</summary>
    private ref struct SshReader
    {
        private readonly ReadOnlySpan<byte> _data;
        private int _pos;

        public SshReader(ReadOnlySpan<byte> data) { _data = data; _pos = 0; }

        public byte[] ReadBytes()
        {
            if (_pos + 4 > _data.Length) throw new FormatException("SSH-Daten zu kurz.");
            uint len = (uint)(_data[_pos] << 24 | _data[_pos + 1] << 16 | _data[_pos + 2] << 8 | _data[_pos + 3]);
            _pos += 4;
            if (len > (uint)(_data.Length - _pos)) throw new FormatException("SSH-Daten zu kurz.");
            var result = _data.Slice(_pos, (int)len).ToArray();
            _pos += (int)len;
            return result;
        }

        public string ReadAscii() => System.Text.Encoding.ASCII.GetString(ReadBytes());

        public BigInteger ReadMpint() => new(ReadBytes(), isUnsigned: false, isBigEndian: true);
    }
}
