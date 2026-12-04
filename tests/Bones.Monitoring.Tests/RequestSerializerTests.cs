using System.Collections.Generic;
using System.Text.Json;
using System.Text.Json.Serialization;

using Xunit;

using Bones.Monitoring;
using Bones.Monitoring.Core;

namespace Bones.Monitoring.Tests
{
    public class RequestSerializerTests
    {
        private class UpdatePasswordCommand
        {
            public string Login { get; set; }
            public string FormerPassword { get; set; }
            public string Password { get; set; }
            public string Token { get; set; }
            [Sensitive]
            public string Pin { get; set; }
            [JsonIgnore]
            public string Internal { get; set; }
            public int Attempts { get; set; }
        }

        private static Dictionary<string, string> Serialize(object request) =>
            JsonSerializer.Deserialize<Dictionary<string, string>>(new RequestSerializer().Serialize(request));

        [Fact]
        public void SensitivePropertiesAreMasked()
        {
            var written = Serialize(new UpdatePasswordCommand
            {
                Login = "jdoe",
                FormerPassword = "old-secret-value",
                Password = "new-secret-value",
                Token = "abc.def.ghi",
                Pin = "1234",
                Internal = "not for logs",
                Attempts = 3
            });

            Assert.Equal("\"jdoe\"", written["Login"]);
            Assert.Equal("3", written["Attempts"]);
            Assert.Equal("***", written["FormerPassword"]);
            Assert.Equal("***", written["Password"]);
            Assert.Equal("***", written["Token"]);
            Assert.Equal("***", written["Pin"]);
            Assert.False(written.ContainsKey("Internal"));
            Assert.DoesNotContain(written.Values, v => v.Contains("secret-value") || v.Contains("abc.def") || v.Contains("1234"));
        }
    }
}
