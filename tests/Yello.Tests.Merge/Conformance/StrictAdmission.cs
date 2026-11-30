using System.Reflection;
using Xunit;
using Yello.Merge;

namespace Yello.Tests.Merge.Conformance;

/// <summary>
/// Stand-ins for the strict admission the port is to gain: <c>ITextReplica.Admit</c> and the two refusals
/// <c>ChangeAdmission.MissingDependency</c> and <c>ChangeAdmission.ImplausibleIdentity</c>. They are reached by name so
/// the cases compile before the port declares them; once it does, replace each call with the member and delete this file.
/// </summary>
/// <remarks>
/// A stand-in that cannot find its member fails the case with that reason, so an activated case is red for the stated
/// reason and never passes vacuously.
/// </remarks>
internal static class StrictAdmission
{
    /// <summary>
    /// The allowance by which a change's identities may advance over what the admitting replica holds. The port's constant is
    /// the dev phase's to record (recommended 2^20); if it differs, change this one to match and record it.
    /// </summary>
    public const int IdentityAllowance = 1 << 20;

    public static ChangeAdmission MissingDependency => Named(nameof(MissingDependency));

    public static ChangeAdmission ImplausibleIdentity => Named(nameof(ImplausibleIdentity));

    /// <summary>
    /// <c>replica.Admit(change)</c>: as <see cref="ITextReplica.Apply"/>, except that a change the replica cannot place now,
    /// or whose identities jump beyond the allowance, is refused and leaves the replica unchanged.
    /// </summary>
    public static ChangeAdmission Admit(ITextReplica replica, TextChange change)
    {
        var admit = typeof(ITextReplica).GetMethod("Admit", BindingFlags.Public | BindingFlags.Instance, [typeof(TextChange)]);

        Assert.True(admit is not null, "ITextReplica declares no Admit(TextChange) yet.");

        return Assert.IsType<ChangeAdmission>(admit.Invoke(replica, [change]));
    }

    private static ChangeAdmission Named(string name)
    {
        Assert.True(Enum.TryParse<ChangeAdmission>(name, ignoreCase: false, out var value), $"ChangeAdmission declares no {name} yet.");

        return value;
    }
}
