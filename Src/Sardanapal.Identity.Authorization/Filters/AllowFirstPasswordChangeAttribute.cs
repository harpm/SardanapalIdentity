namespace Sardanapal.Identity.Authorization.Filters
{
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, Inherited = true)]
    public sealed class AllowFirstPasswordChangeAttribute : Attribute
    {
    }
}
