using System;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bones.Monitoring.Core
{
    public class RequestSerializer : IRequestSerializer
    {
        private static readonly JsonSerializerOptions Options = new JsonSerializerOptions
        {
            Converters =
            {
                new RequestJsonConverter()
            }
        };

        public string Serialize(object request)
        {
            return JsonSerializer.Serialize(request, options: Options);
        }
    }

    /// <summary>
    /// Writes each public property of the request, its value serialized as a JSON string. Properties marked
    /// [JsonIgnore] are left out; properties marked [Sensitive], or whose name contains password, secret or token,
    /// are written as "***". Only the request's own properties are checked, not those of the objects it holds.
    /// </summary>
    public class RequestJsonConverter : JsonConverter<object>
    {
        internal const string MASK = "***";

        private static readonly string[] SensitiveNameParts = { "password", "secret", "token" };

        public override object Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            throw new NotImplementedException();
        }

        public override void Write(Utf8JsonWriter writer, object value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();

            var properties = value.GetType().GetProperties();
            foreach (var prop in properties)
            {
                if (IsIgnored(prop))
                {
                    continue;
                }

                if (IsSensitive(prop))
                {
                    writer.WriteString(prop.Name, MASK);
                    continue;
                }

                try
                {
                    var propValue = prop.GetValue(value);

                    // Serialize the property value to a string
                    string serializedPropValue = JsonSerializer.Serialize(propValue, prop.PropertyType, options);

                    // Write property name
                    writer.WritePropertyName(prop.Name);

                    // Use the string directly to write to the writer
                    writer.WriteStringValue(serializedPropValue);
                }
                catch
                {
                    // Ignorer l'exception et continuer
                    writer.WriteString(prop.Name, "Error: property serializing failed");
                }
            }

            writer.WriteEndObject();
        }

        private static bool IsIgnored(PropertyInfo prop)
        {
            var ignore = prop.GetCustomAttribute<JsonIgnoreAttribute>();
            return ignore != null && ignore.Condition != JsonIgnoreCondition.Never;
        }

        private static bool IsSensitive(PropertyInfo prop)
        {
            return prop.IsDefined(typeof(SensitiveAttribute), true)
                || SensitiveNameParts.Any(part => prop.Name.Contains(part, StringComparison.OrdinalIgnoreCase));
        }
    }
}
