using SupportHub.Auth;
using SupportHub.Common.Enums;

namespace SupportHub.UnitTests;

public sealed class UserAccessTests
{
    [Fact]
    [Trait("Req", "AUTH-012")]
    public void A_tenant_admin_may_do_what_an_operator_may_and_roles_stay_in_their_tenant()
    {
        var access = new UserAccess("lead@example.test", false,
            new Dictionary<string, TenantRole> { ["bags"] = TenantRole.TenantAdmin, ["perfume"] = TenantRole.Operator });

        Assert.True(access.Has("bags", TenantRole.Operator));
        Assert.True(access.Has("bags", TenantRole.TenantAdmin));
        Assert.True(access.Has("perfume", TenantRole.Operator));
        Assert.False(access.Has("perfume", TenantRole.TenantAdmin));
        Assert.False(access.Has("shoes", TenantRole.Operator));
    }
}
