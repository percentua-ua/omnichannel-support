using Microsoft.Extensions.Configuration;
using SupportHub.Auth;
using SupportHub.Common.Enums;
using SupportHub.Core.Tenancy;

namespace SupportHub.UnitTests;

public sealed class AuthSettingsTests
{
    private static AuthSettings Load(Dictionary<string, string?> auth)
    {
        var settings = new Dictionary<string, string?>
        {
            ["Tenants:perfume:Name"] = "Aroma Lane",
            ["Tenants:perfume:Mongo:Database"] = "supporthub_perfume",
            ["Tenants:bags:Name"] = "Mira Bags",
            ["Tenants:bags:Mongo:Database"] = "supporthub_bags"
        };
        foreach (var (key, value) in auth)
        {
            settings[$"Auth:{key}"] = value;
        }
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return AuthSettings.Load(configuration, TenantSettings.Load(configuration, AppContext.BaseDirectory));
    }

    [Fact]
    [Trait("Req", "AUTH-010")]
    public void Users_and_super_admins_are_read_with_case_insensitive_emails()
    {
        var settings = Load(new()
        {
            ["SuperAdmins:0"] = "Boss@Example.test",
            ["Users:0:Email"] = "Op@Example.test",
            ["Users:0:Tenants:perfume"] = "Operator",
            ["Users:1:Email"] = "lead@example.test",
            ["Users:1:Tenants:bags"] = "tenantadmin"
        });

        var op = settings.Find("op@example.TEST");
        Assert.NotNull(op);
        Assert.False(op.IsSuperAdmin);
        Assert.Equal(TenantRole.Operator, op.RoleIn("perfume"));
        Assert.Null(op.RoleIn("bags"));
        Assert.Equal(TenantRole.TenantAdmin, settings.Find("lead@example.test")!.RoleIn("bags"));
        var boss = settings.Find("boss@example.test")!;
        Assert.True(boss.IsSuperAdmin);
        Assert.Equal(TenantRole.TenantAdmin, boss.RoleIn("perfume"));
        Assert.Equal(TenantRole.TenantAdmin, boss.RoleIn("bags"));
        Assert.Null(settings.Find("nobody@example.test"));
        Assert.Equal(TimeSpan.FromMinutes(15), settings.AccessTokenLifetime);
        Assert.Equal(TimeSpan.FromDays(7), settings.RefreshTokenLifetime);
    }

    [Fact]
    [Trait("Req", "AUTH-011")]
    public void Every_configuration_problem_is_reported_in_one_error()
    {
        var error = Assert.Throws<InvalidOperationException>(() => Load(new()
        {
            ["SuperAdmins:0"] = "boss@example.test",
            ["SuperAdmins:1"] = "not-an-email",
            ["Users:0:Email"] = "BOSS@example.test",
            ["Users:0:Tenants:perfume"] = "Operator",
            ["Users:1:Email"] = "x@example.test",
            ["Users:1:Tenants:shoes"] = "Operator",
            ["Users:2:Email"] = "w@example.test",
            ["AccessTokenLifetime"] = "08:00:00",
            ["RefreshTokenLifetime"] = "01:00:00"
        }));

        Assert.Contains("'not-an-email' is not an email address", error.Message, StringComparison.Ordinal);
        Assert.Contains("'boss@example.test' is configured more than once", error.Message, StringComparison.Ordinal);
        Assert.Contains("x@example.test: unknown tenant 'shoes'", error.Message, StringComparison.Ordinal);
        Assert.Contains("w@example.test: no tenants", error.Message, StringComparison.Ordinal);
        Assert.Contains("RefreshTokenLifetime longer", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [Trait("Req", "AUTH-011")]
    [InlineData("Users:0:Tenants:bags", "Owner")]
    [InlineData("AccessTokenLifetime", "soon")]
    [InlineData("Userz:0:Email", "typo@example.test")]
    public void Values_the_binder_cannot_read_stop_startup(string key, string value)
    {
        var settings = new Dictionary<string, string?> { ["Users:0:Email"] = "x@example.test", ["Users:0:Tenants:perfume"] = "Operator", [key] = value };

        Assert.Throws<InvalidOperationException>(() => Load(settings));
    }

    [Fact]
    [Trait("Req", "AUTH-010")]
    public void No_auth_section_means_nobody_can_sign_in()
    {
        var settings = Load([]);

        Assert.Equal(0, settings.UserCount);
        Assert.Equal(TenantRole.TenantAdmin, settings.ServiceAccess.RoleIn("bags"));
    }
}
