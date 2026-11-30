using System.Reflection;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Xunit;
using Yello.Infrastructure.Persistence;

namespace Yello.Tests.Slices.Spaces;

/// <summary>
/// The lost-Space classifier: a foreign-key conflict (547) and a deadlock victim (1205), wrapped as EF Core wraps them or
/// not, are each a write that lost its Space; any other database error is not. The pipeline re-resolves on either and
/// rethrows when the Membership stands, so this only decides when to ask.
/// </summary>
/// <remarks>
/// <b>Why not over the wire.</b> A deadlock between a Space-scoped write and the Space's cascading deletion has no
/// deterministic seam: under read committed snapshot the write holds no lock the deletion can be made to wait on first. The
/// exception is built as the provider builds it, through its own factory, so the classifier reads a real
/// <see cref="SqlException"/>.
/// </remarks>
[Trait("Suite", "Slices")]
[Trait("Priority", "P2")]
[Trait("Requirement", "AD-3")]
[Trait("Requirement", "AR-34")]
public sealed class ReferenceConflictTests
{
    /// <summary>
    /// 547 and 1205 are a lost Space, bare or inside a <see cref="DbUpdateException"/>; 2627 and 4060 are not.
    /// </summary>
    /// <param name="number">The SQL Server error number.</param>
    /// <param name="lost">Whether it is classified as a lost Space.</param>
    [Theory]
    [InlineData(547, true)]
    [InlineData(1205, true)]
    [InlineData(2627, false)]
    [InlineData(4060, false)]
    public void A_reference_conflict_or_a_deadlock_victim_is_a_lost_Space_and_nothing_else_is(int number, bool lost)
    {
        var sql = SqlExceptionNumbered(number);

        Assert.Equal(number, sql.Number);
        Assert.Equal(lost, ReferenceConflict.IsReferenceConflict(sql));
        Assert.Equal(lost, ReferenceConflict.IsReferenceConflict(new DbUpdateException("wrapped", sql)));
    }

    private static SqlException SqlExceptionNumbered(int number)
    {
        const BindingFlags instanceMembers = BindingFlags.NonPublic | BindingFlags.Instance;

        var errorConstructor = typeof(SqlError).GetConstructors(instanceMembers).OrderByDescending(candidate => candidate.GetParameters().Length).First();
        var error = Assert.IsType<SqlError>(errorConstructor.Invoke([.. errorConstructor.GetParameters().Select(parameter => ArgumentFor(parameter, number))]));

        var errors = Assert.IsType<SqlErrorCollection>(Activator.CreateInstance(typeof(SqlErrorCollection), nonPublic: true));

        typeof(SqlErrorCollection).GetMethod("Add", instanceMembers)!.Invoke(errors, [error]);

        var create = typeof(SqlException).GetMethods(BindingFlags.NonPublic | BindingFlags.Static)
            .Single(method => method.Name == "CreateException" && method.GetParameters() is [{ ParameterType: var first }, { ParameterType: var second }] && first == typeof(SqlErrorCollection) && second == typeof(string));

        return Assert.IsType<SqlException>(create.Invoke(null, [errors, "16.00.0000"]));
    }

    private static object? ArgumentFor(ParameterInfo parameter, int number) => parameter.ParameterType switch
    {
        var type when type == typeof(int) && parameter.Position == 0 => number,
        var type when type == typeof(string) => "isolation",
        var type when type.IsValueType => Activator.CreateInstance(type),
        _ => null,
    };
}
