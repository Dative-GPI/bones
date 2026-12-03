using System;
using System.Linq;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Xunit;

namespace Bones.X509.Tests
{
    public class CertificateHelperTests
    {
        [Fact]
        public void TestRootLeaf()
        {
            var root = X509CertificateHelper.CreateRoot("cm", "ou", "o", "l", "s");

            var leaf = root.CreateLeaf("cm2", "ou", "o", "l", "s");

            Assert.True(leaf.IsLeaf(root));
            Assert.True(leaf.IsSignedBy(root));
        } 

        [Fact]
        public void TestRootIntermediateLeaf()
        {
            var root = X509CertificateHelper.CreateRoot("cm", "ou", "o", "l", "s");

            var intermediate = root.CreateIntermediate("cm1", "ou", "o", "l", "s");

            var leaf = intermediate.CreateLeaf("cm2", "ou", "o", "l", "s");

            Assert.True(leaf.IsLeaf(root, intermediate));
            Assert.True(leaf.IsSignedBy(intermediate));

            Assert.False(leaf.IsLeaf(intermediate));
            Assert.False(leaf.IsSignedBy(root));
        }


        [Fact]
        public void TestBadRoot()
        {
            var root = X509CertificateHelper.CreateRoot("cm", "ou", "o", "l", "s");

            var root2 = X509CertificateHelper.CreateRoot("cm", "ou", "o", "l", "s");

            var leaf = root2.CreateLeaf("cm2", "ou", "o", "l", "s");

            Assert.False(leaf.IsLeaf(root));
            Assert.False(leaf.IsSignedBy(root));
        }

        [Fact]
        public void TestMissingIntermediate()
        {
            var root = X509CertificateHelper.CreateRoot("cm", "ou", "o", "l", "s");

            var intermediate1 = root.CreateIntermediate("cm1", "ou", "o", "l", "s");

            var leaf = intermediate1.CreateLeaf("cm2", "ou", "o", "l", "s");

            Assert.False(leaf.IsLeaf(root));
            Assert.False(leaf.IsSignedBy(root));
        }


        [Fact]
        public void TestBadIntermediate()
        {
            var root = X509CertificateHelper.CreateRoot("cm", "ou", "o", "l", "s");

            var intermediate1 = root.CreateIntermediate("cm1", "ou", "o", "l", "s");
            var intermediate2 = root.CreateIntermediate("cm2", "ou", "o", "l", "s");

            var leaf = intermediate2.CreateLeaf("cm2", "ou", "o", "l", "s");

            Assert.False(leaf.IsLeaf(root, intermediate1));
            Assert.False(leaf.IsSignedBy(root));
            Assert.False(leaf.IsSignedBy(intermediate1));
        }

        [Fact]
        public void TestSignedByRejectsInvalidSignature()
        {
            var root = X509CertificateHelper.CreateRoot("cm", "ou", "o", "l", "s");
            var intermediate = root.CreateIntermediate("cm1", "ou", "o", "l", "s");

            // Same issuer name and authority key identifier as the intermediate, but signed with another key
            var forged = CreateCertificateClaimingIssuer(intermediate);

            Assert.Equal(intermediate.Subject, forged.Issuer);
            Assert.False(forged.IsSignedBy(intermediate));
            Assert.False(forged.IsLeaf(root, intermediate));
        }

        [Fact]
        public void TestSignedByRejectsExpiredCertificate()
        {
            var root = X509CertificateHelper.CreateRoot("cm", "ou", "o", "l", "s");

            using var key = RSA.Create(2048);
            var request = new CertificateRequest("CN=expired", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            var expired = request.Create(root, DateTimeOffset.UtcNow.AddHours(-23), DateTimeOffset.UtcNow.AddHours(-1), X509CertificateHelper.GenerateSerialNumber());

            Assert.False(expired.IsSignedBy(root));
            Assert.False(expired.IsLeaf(root));
        }

        [Fact]
        public void TestSignedByAcceptsPublicPartOfIssuedCertificate()
        {
            var root = X509CertificateHelper.CreateRoot("cm", "ou", "o", "l", "s");
            var intermediate = root.CreateIntermediate("cm1", "ou", "o", "l", "s");
            var leaf = intermediate.CreateLeaf(Guid.NewGuid().ToString(), "ou", "o", "l", "s");

            // As a source receives it (PFX with the chain) and sends it back (public part only)
            var pfx = leaf.ExportCertificateChainToPfx(null, intermediate.GetPublicCertificate());
            var reloaded = X509CertificateLoader.LoadPkcs12Collection(pfx, null).First(c => c.HasPrivateKey);
            var sent = X509CertificateLoader.LoadCertificate(reloaded.Export(X509ContentType.Cert));

            Assert.True(sent.IsSignedBy(intermediate));
            Assert.True(sent.IsSignedBy(intermediate.GetPublicCertificate()));
        }

        [Fact]
        public void TestLeafRejectsIntermediateNotIssuedByRoot()
        {
            var root = X509CertificateHelper.CreateRoot("cm", "ou", "o", "l", "s");
            var otherRoot = X509CertificateHelper.CreateRoot("cm1", "ou", "o", "l", "s");

            var leaf = otherRoot.CreateLeaf("cm2", "ou", "o", "l", "s");

            // The given intermediate is a root of its own: it must not be trusted as an anchor
            Assert.False(leaf.IsLeaf(root, otherRoot));
            Assert.True(leaf.IsLeaf(otherRoot));
        }

        private static X509Certificate2 CreateCertificateClaimingIssuer(X509Certificate2 issuer)
        {
            var issuerKeyIdentifier = issuer.Extensions.OfType<X509SubjectKeyIdentifierExtension>().Single();

            using var otherIssuerKey = RSA.Create(2048);
            var otherIssuerRequest = new CertificateRequest(issuer.SubjectName, otherIssuerKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            otherIssuerRequest.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
            otherIssuerRequest.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign, true));
            otherIssuerRequest.CertificateExtensions.Add(new X509SubjectKeyIdentifierExtension(issuerKeyIdentifier.SubjectKeyIdentifier, false));
            var otherIssuer = otherIssuerRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddYears(1));

            using var key = RSA.Create(2048);
            var request = new CertificateRequest($"CN={Guid.NewGuid()}", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            request.CertificateExtensions.Add(X509AuthorityKeyIdentifierExtension.CreateFromSubjectKeyIdentifier(issuerKeyIdentifier));
            return request.Create(otherIssuer, DateTimeOffset.UtcNow.AddMinutes(-30), DateTimeOffset.UtcNow.AddMonths(6), X509CertificateHelper.GenerateSerialNumber());
        }

        [Theory]
        [InlineData("3f2b1c9e-0000-4000-8000-000000000001", "DAT-Foundation", "DATIVE", "Lyon", "Rhone")]
        [InlineData("cm", "ou", "o", "l", "s")]
        [InlineData("Capteur n°1", "Équipe", "DATIVE", "Lyon", "Rhône")]
        public void TestSubjectEncodingUnchanged(string commonName, string organisationUnit, string organisation, string locality, string state)
        {
            var root = X509CertificateHelper.CreateRoot(commonName, organisationUnit, organisation, locality, state);

            // What the subject string used to be parsed into
            var previous = new X500DistinguishedName($"CN={commonName}, OU={organisationUnit}, O={organisation}, L={locality}, S={state}, C=FR");

            Assert.Equal(Convert.ToHexString(previous.RawData), Convert.ToHexString(root.SubjectName.RawData));
        }

        [Fact]
        public void TestSubjectKeepsSeparatorsInsideValues()
        {
            var root = X509CertificateHelper.CreateRoot("cm", "ou", "o", "l", "s");

            var leaf = root.CreateLeaf("device, O=Other", "ou", "o", "l", "s");

            Assert.Equal("device, O=Other", leaf.GetCommonName());
            Assert.DoesNotContain(leaf.SubjectName.EnumerateRelativeDistinguishedNames(), rdn => rdn.GetSingleElementValue() == "Other");
            Assert.True(leaf.IsSignedBy(root));
        }

        [Fact]
        public void TestSerialNumbersArePositiveAndUnique()
        {
            var serials = Enumerable.Range(0, 200).Select(_ => X509CertificateHelper.GenerateSerialNumber()).ToList();

            Assert.All(serials, serial =>
            {
                Assert.Equal(16, serial.Length);
                Assert.Equal(0, serial[0] & 0x80);
                Assert.NotEqual(0, serial[0]);
            });
            Assert.Equal(serials.Count, serials.Select(Convert.ToHexString).Distinct().Count());
        }
    }
}
