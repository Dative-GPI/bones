using System;
using System.Formats.Asn1;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Bones.X509
{
    public static class X509CertificateHelper
    {
        public static X509Certificate2 CreateRoot(string commonName, string organisationUnit, string organisation, string locality, string state, string country = "FR", int year = 20)
        {
            X509Certificate2 root;

            using (RSA rsa = RSA.Create(2048))
            {
                CertificateRequest req = new CertificateRequest(BuildSubject(commonName, organisationUnit, organisation, locality, state, country),
                    rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);

                req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 12, true));

                req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));

                req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, false));

                root = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddYears(year));
            }

            return root;
        }

        public static X509Certificate2 CreateIntermediate(this X509Certificate2 cert, string commonName, string organisationUnit,
            string organisation, string locality, string state, string country = "FR", int year = 10)
        {
            X509Certificate2 intermediate;

            if (!cert.CanCertSign())
                throw new ArgumentException("The certificate should be able to sign certificate in order to create intermediate");

            using (RSA rsa = RSA.Create(2048))
            {
                CertificateRequest req = new CertificateRequest(BuildSubject(commonName, organisationUnit, organisation, locality, state, country),
                    rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);

                req.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 12, true));

                req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));

                var issuerSubjectKey = cert.Extensions
                    .Cast<X509Extension>()
                    .Single(e => e is X509SubjectKeyIdentifierExtension)
                    .RawData;

                req.CertificateExtensions.Add(new X509AuthorityKeyIdentifier(issuerSubjectKey, false));

                req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, false));

                var notBefore = DateTimeOffset.UtcNow.AddDays(-1);
                if (notBefore < cert.NotBefore) notBefore = new DateTimeOffset(cert.NotBefore);

                var notAfter = DateTimeOffset.UtcNow.AddYears(year);
                if (notAfter > cert.NotAfter) notAfter = new DateTimeOffset(cert.NotAfter);

                intermediate = req.Create(cert, notBefore, notAfter, GenerateSerialNumber()).CopyWithPrivateKey(rsa);
            }

            return intermediate;
        }

        public static X509Certificate2 CreateLeaf(this X509Certificate2 cert, string commonName, string organisationUnit,
            string organisation, string locality, string state, string country = "FR", int year = 2)
        {
            X509Certificate2 leaf;

            if (!cert.CanCertSign())
                throw new ArgumentException("The certificate should be able to sign certificate in order to create intermediate");

            using (RSA rsa = RSA.Create(2048))
            {
                CertificateRequest req = new CertificateRequest(BuildSubject(commonName, organisationUnit, organisation, locality, state, country),
                    rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);

                req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));

                req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));

                var issuerSubjectKey = cert.Extensions
                    .Cast<X509Extension>()
                    .Single(e => e is X509SubjectKeyIdentifierExtension)
                    .RawData;

                req.CertificateExtensions.Add(new X509AuthorityKeyIdentifier(issuerSubjectKey, false));
                req.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(req.PublicKey, false));

                var notBefore = DateTimeOffset.UtcNow.AddDays(-1);
                if (notBefore < cert.NotBefore) notBefore = new DateTimeOffset(cert.NotBefore);

                var notAfter = DateTimeOffset.UtcNow.AddYears(year);
                if (notAfter > cert.NotAfter) notAfter = new DateTimeOffset(cert.NotAfter);

                req.CertificateExtensions.Add(
                    new X509EnhancedKeyUsageExtension(
                        new OidCollection {
                            new Oid("1.3.6.1.5.5.7.3.2"), // TLS Client auth
                            new Oid("1.3.6.1.5.5.7.3.1")  // TLS Server auth
                        },
                        false));


                leaf = req.Create(cert, notBefore, notAfter, GenerateSerialNumber()).CopyWithPrivateKey(rsa);
            }

            return leaf;
        }

        public static X509Certificate2 GetPublicCertificate(this X509Certificate2 cert)
        {
            return X509CertificateLoader.LoadCertificate(cert.Export(X509ContentType.Cert));
        }


        public static byte[] ExportCertificateChainToPfx(this X509Certificate2 cert, string password, params X509Certificate2[] chain)
        {
            var certCollection = new X509Certificate2Collection(cert);
            if (chain != default)
            {
                certCollection.AddRange(chain);
            }
            return certCollection.Export(X509ContentType.Pkcs12, password);
        }

        /// <summary>
        /// True when <paramref name="leaf"/> chains up to <paramref name="root"/>, through the given intermediates if any,
        /// with valid signatures and validity periods. Only the root is trusted: an intermediate that is not itself issued
        /// by the root does not make the chain valid.
        /// </summary>
        public static bool IsLeaf(this X509Certificate2 leaf, X509Certificate2 root, params X509Certificate2[] intermediates)
        {
            using var chain = CreateChain(root);
            if (intermediates != null)
            {
                chain.ChainPolicy.ExtraStore.AddRange(intermediates);
            }

            return chain.Build(leaf);
        }

        /// <summary>
        /// True when <paramref name="leaf"/> is directly issued by <paramref name="parent"/>: the signature is checked with
        /// the parent's key, and both validity periods must cover the current time.
        /// </summary>
        public static bool IsSignedBy(this X509Certificate2 leaf, X509Certificate2 parent)
        {
            using var chain = CreateChain(parent);
            // The parent is the trust anchor and may be an intermediate: the chain then stops before any self-signed root,
            // which X509Chain reports as an unknown authority. Every other error (signature, validity) still fails the build.
            chain.ChainPolicy.VerificationFlags = X509VerificationFlags.AllowUnknownCertificateAuthority;

            return chain.Build(leaf)
                && chain.ChainElements.Count == 2
                && chain.ChainElements[0].Certificate.Thumbprint == leaf.Thumbprint
                && chain.ChainElements[1].Certificate.Thumbprint == parent.Thumbprint;
        }

        private static X509Chain CreateChain(X509Certificate2 trustAnchor)
        {
            var chain = new X509Chain(false);
            chain.ChainPolicy.RevocationMode = X509RevocationMode.NoCheck;
            chain.ChainPolicy.TrustMode = X509ChainTrustMode.CustomRootTrust;
            chain.ChainPolicy.VerificationFlags = X509VerificationFlags.NoFlag;
            chain.ChainPolicy.CustomTrustStore.Add(trustAnchor);
            return chain;
        }

        public static bool IsRoot(this X509Certificate2 cert) => cert.Extensions.Cast<object>()
            .Any(e => e is X509BasicConstraintsExtension constraint && constraint.CertificateAuthority);

        public static bool CanCertSign(this X509Certificate2 cert) => cert.Extensions.Cast<object>()
            .Any(e => e is X509KeyUsageExtension usage && (usage.KeyUsages & X509KeyUsageFlags.KeyCertSign) == X509KeyUsageFlags.KeyCertSign);

        public static string GetCommonName(this X509Certificate2 cert) => cert.GetNameInfo(X509NameType.SimpleName, false);

        /// <summary>
        /// A random positive serial number of 128 bits (RFC 5280 asks for a positive integer of at most 20 octets).
        /// </summary>
        public static byte[] GenerateSerialNumber()
        {
            var serial = RandomNumberGenerator.GetBytes(16);
            // Clear the sign bit and set the next one, so the number is positive and its encoding minimal
            serial[0] = (byte)((serial[0] & 0x7F) | 0x40);
            return serial;
        }

        /// <summary>
        /// Builds the subject from its parts, so that a comma or an equal sign in a value stays inside that value.
        /// Values are encoded as PrintableString when possible and UTF8String otherwise, as the string parser did.
        /// </summary>
        internal static X500DistinguishedName BuildSubject(string commonName, string organisationUnit, string organisation,
            string locality, string state, string country)
        {
            var builder = new X500DistinguishedNameBuilder();
            // The builder writes the attributes in reverse order of addition: add them from the most specific
            builder.Add("2.5.4.3", commonName, Encoding(commonName));             // CN
            builder.Add("2.5.4.11", organisationUnit, Encoding(organisationUnit)); // OU
            builder.Add("2.5.4.10", organisation, Encoding(organisation));         // O
            builder.Add("2.5.4.7", locality, Encoding(locality));                  // L
            builder.Add("2.5.4.8", state, Encoding(state));                        // S
            builder.AddCountryOrRegion(country);
            return builder.Build();
        }

        private static UniversalTagNumber Encoding(string value) =>
            value.All(IsPrintable) ? UniversalTagNumber.PrintableString : UniversalTagNumber.UTF8String;

        private static bool IsPrintable(char c) =>
            (c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || " '()+,-./:=?".IndexOf(c) >= 0;
    }
}
