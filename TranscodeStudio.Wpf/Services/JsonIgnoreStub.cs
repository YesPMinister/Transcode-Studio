// net48 没有 System.Text.Json；共享的 EncodeProfile.cs 上挂着这个特性，
// 这里补一个同名 stub，让同一份源码在 .NET Framework 下也能编译。
// 真正的序列化由 Services/Json.cs 负责，它会认这个特性并跳过对应属性。
namespace System.Text.Json.Serialization
{
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Field)]
    internal sealed class JsonIgnoreAttribute : Attribute
    {
    }
}
