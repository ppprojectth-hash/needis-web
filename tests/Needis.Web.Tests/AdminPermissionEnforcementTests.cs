using System.Reflection;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Needis.Web.Authorization;
using Xunit;

namespace Needis.Web.Tests;

/// <summary>
/// BUG-001 regression: every state-changing admin action (and the Create/Edit forms that lead
/// to it) must demand a non-".View" permission on the server side. View-only roles
/// (e.g. Viewer) must not be able to write.
/// </summary>
public class AdminPermissionEnforcementTests
{
    private static readonly string[] WriteGetNames =
        ["Create", "Edit", "CreateItem", "EditItem", "ManageTags"];

    private static IEnumerable<Type> AdminControllers() =>
        typeof(Program).Assembly.GetTypes()
            .Where(t => typeof(Controller).IsAssignableFrom(t) && !t.IsAbstract
                        && t.GetCustomAttributes<AreaAttribute>().Any(a => a.RouteValue == "Admin")
                        && t.Name != "AccountController");

    private static IEnumerable<string> EffectiveKeys(Type c, MethodInfo m) =>
        c.GetCustomAttributes<RequirePermissionAttribute>(true)
            .Concat(m.GetCustomAttributes<RequirePermissionAttribute>(true))
            .Select(a => a.Policy!.Replace("Permission:", ""));

    public static IEnumerable<object[]> WriteActions()
    {
        foreach (var c in AdminControllers())
            foreach (var m in c.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                var isPost = m.GetCustomAttributes().Any(a =>
                    a is HttpPostAttribute or HttpPutAttribute or HttpDeleteAttribute);
                var isWriteForm = !isPost && WriteGetNames.Contains(m.Name)
                                  && !m.GetCustomAttributes().Any(a => a is HttpPostAttribute);
                if (isPost || isWriteForm)
                    yield return [$"{c.Name}.{m.Name}{(isPost ? "[POST]" : "")}", c, m];
            }
    }

    [Theory]
    [MemberData(nameof(WriteActions))]
    public void Write_action_requires_non_view_permission(string name, Type controller, MethodInfo method)
    {
        var keys = EffectiveKeys(controller, method).ToList();
        Assert.True(keys.Any(k => !k.EndsWith(".View")),
            $"{name} is reachable with only view-level permissions: [{string.Join(", ", keys)}]");
    }

    [Fact]
    public void Every_controller_is_authorized()
    {
        foreach (var c in AdminControllers())
            Assert.True(c.GetCustomAttributes<AuthorizeAttribute>(true).Any(), $"{c.Name} lacks [Authorize]");
    }
}
