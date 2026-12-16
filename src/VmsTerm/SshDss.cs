using System.Numerics;
using Renci.SshNet;
using Renci.SshNet.Security;
using Renci.SshNet.Security.Cryptography;
using VmsTerm.Core.Net;

namespace VmsTerm;

/// <summary>
/// Rüstet SSH.NET mit dem Host-Schlüssel-Verfahren ssh-dss nach. SSH.NET hat DSA entfernt,
/// der SSH-Server von OpenVMS V7.3-2 bietet aber nichts anderes an.
/// </summary>
internal static class SshDss
{
    /// <summary>Hängt ssh-dss hinten an die Liste an. Moderne Server wählen weiterhin ein besseres Verfahren.</summary>
    public static void Register(ConnectionInfo info)
    {
        if (info.HostKeyAlgorithms.ContainsKey(DssPublicKey.Name)) return;
        info.HostKeyAlgorithms.Add(DssPublicKey.Name, blob => new DssHostAlgorithm(DssPublicKey.Parse(blob)));
    }

    private sealed class DssHostAlgorithm : KeyHostAlgorithm
    {
        private readonly DssPublicKey _key;

        public DssHostAlgorithm(DssPublicKey key)
            : base(DssPublicKey.Name, new DssKey(key), new DssVerifier(key))
        {
            _key = key;
        }

        /// <summary>Unverändert die Bytes des Servers, damit Fingerprint und Prüfung genau darauf beruhen.</summary>
        public override byte[] Data => _key.Blob;

        public override bool VerifySignature(byte[] data, byte[] signature) => _key.Verify(data, signature);

        public override byte[] Sign(byte[] data) => throw new NotSupportedException("ssh-dss wird nur geprüft.");
    }

    private sealed class DssKey : Key
    {
        private readonly DssPublicKey _key;
        private readonly DssVerifier _verifier;

        public DssKey(DssPublicKey key)
        {
            _key = key;
            _verifier = new DssVerifier(key);
        }

        public override BigInteger[] Public => new[] { _key.P, _key.Q, _key.G, _key.Y };
        public override int KeyLength => _key.KeyLength;
        protected override DigitalSignature DigitalSignature => _verifier;
        public override string ToString() => DssPublicKey.Name;
    }

    private sealed class DssVerifier : DigitalSignature
    {
        private readonly DssPublicKey _key;
        public DssVerifier(DssPublicKey key) => _key = key;
        public override bool Verify(byte[] input, byte[] signature) => _key.Verify(input, signature);
        public override byte[] Sign(byte[] input) => throw new NotSupportedException("ssh-dss wird nur geprüft.");
    }
}
