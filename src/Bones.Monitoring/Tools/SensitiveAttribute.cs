using System;

namespace Bones.Monitoring
{
    /// <summary>
    /// Marks a request property whose value must never reach the logs or the traces (password, token, key):
    /// <see cref="Core.RequestSerializer"/> writes it as "***".
    /// </summary>
    [AttributeUsage(AttributeTargets.Property, Inherited = true)]
    public sealed class SensitiveAttribute : Attribute
    {
    }
}
