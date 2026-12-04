using DSC.Application.Authorization;
using DSC.Application.Interfaces;
using DSC.Domain.Exceptions;

namespace DSC.UnitTests.Application;

/// <summary>Autorización por recurso: el propio dirigente o los roles privilegiados indicados.</summary>
public class ResourceAccessGuardTests
{
    private const string Director = "DISTRICT_DIRECTOR";
    private const string Secretary = "DISTRICT_SECRETARY";

    [Fact]
    public void Owner_CanAccessOwnResource()
    {
        var guard = new ResourceAccessGuard(new FakeUser(personId: 7, roles: ["SCOUT_LEADER"]));

        Assert.True(guard.CanAccess(ownerPersonId: 7));
        guard.EnsureCanAccess(ownerPersonId: 7);
    }

    [Fact]
    public void Leader_CannotAccessAnotherLeadersResource()
    {
        var guard = new ResourceAccessGuard(new FakeUser(personId: 7, roles: ["SCOUT_LEADER"]));

        Assert.False(guard.CanAccess(ownerPersonId: 8, Director));
        Assert.Throws<ResourceAccessDeniedException>(() => guard.EnsureCanAccess(8, Director));
    }

    [Theory]
    [InlineData(Director)]
    [InlineData(Secretary)]
    public void PrivilegedRole_CanAccessAnyLeadersResource(string role)
    {
        var guard = new ResourceAccessGuard(new FakeUser(personId: 1, roles: [role]));

        Assert.True(guard.CanAccess(8, Director, Secretary));
        guard.EnsureCanAccess(8, Director, Secretary);
    }

    [Fact]
    public void RoleNotListedForTheUseCase_DoesNotGrantAccess()
    {
        var guard = new ResourceAccessGuard(new FakeUser(personId: 1, roles: ["ADMIN"]));

        Assert.False(guard.CanAccess(8, Director, Secretary));
        Assert.Throws<ResourceAccessDeniedException>(() =>
            guard.EnsureCanAccess(8, Director, Secretary)
        );
    }

    [Fact]
    public void RoleComparison_IsExactAndCaseSensitive()
    {
        var guard = new ResourceAccessGuard(
            new FakeUser(personId: 1, roles: ["district_director"])
        );

        Assert.False(guard.CanAccess(8, Director));
    }

    [Fact]
    public void PrivilegedRole_IsDecidedByTheCurrentUserIsInRole()
    {
        var guard = new ResourceAccessGuard(
            new FakeUser(personId: 1, roles: [], isInRole: role => role == Director)
        );

        Assert.True(guard.CanAccess(8, Director));
    }

    [Fact]
    public void UserWithoutPersonId_IsNeverTreatedAsOwner()
    {
        var guard = new ResourceAccessGuard(new FakeUser(personId: null, roles: ["SCOUT_LEADER"]));

        Assert.False(guard.CanAccess(ownerPersonId: null));
        Assert.False(guard.CanAccess(ownerPersonId: 7));
        Assert.Throws<ResourceAccessDeniedException>(() => guard.EnsureCanAccess(null));
    }

    [Fact]
    public void ResourceWithoutOwner_IsOnlyAccessibleToPrivilegedRoles()
    {
        var leader = new ResourceAccessGuard(new FakeUser(personId: 7, roles: ["SCOUT_LEADER"]));
        var director = new ResourceAccessGuard(new FakeUser(personId: 7, roles: [Director]));

        Assert.False(leader.CanAccess(ownerPersonId: null, Director));
        Assert.True(director.CanAccess(ownerPersonId: null, Director));
    }

    [Fact]
    public void AnonymousUser_IsDenied()
    {
        var guard = new ResourceAccessGuard(
            new FakeUser(personId: 7, roles: [Director], isAuthenticated: false)
        );

        Assert.False(guard.CanAccess(ownerPersonId: 7, Director));
    }

    [Fact]
    public void DeniedException_DoesNotLeakResourceData()
    {
        var guard = new ResourceAccessGuard(new FakeUser(personId: 7, roles: ["SCOUT_LEADER"]));

        var ex = Assert.Throws<ResourceAccessDeniedException>(() => guard.EnsureCanAccess(8));

        Assert.DoesNotContain("8", ex.Message);
        Assert.DoesNotContain("7", ex.Message);
    }

    private sealed class FakeUser(
        long? personId,
        string[] roles,
        bool isAuthenticated = true,
        Func<string, bool>? isInRole = null
    ) : ICurrentUser
    {
        public long? Id => 1;
        public long? PersonId => personId;
        public string? Username => "tester";
        public string? Email => null;
        public IEnumerable<string> Roles => roles;
        public bool IsAuthenticated => isAuthenticated;

        public bool IsInRole(string role) => isInRole?.Invoke(role) ?? roles.Contains(role);
    }
}
