using System;
using System.Linq;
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
