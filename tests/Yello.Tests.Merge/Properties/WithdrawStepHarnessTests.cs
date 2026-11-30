using Xunit;

namespace Yello.Tests.Merge.Properties;

/// <summary>
/// The property harness withdraws as the server's refusal makes a client withdraw: a replica takes back its latest own
/// change that nothing builds on. Without such a step the generated sessions never reach <c>Withdraw</c>, and convergence
/// after a withdrawal is covered only by fixed cases.
/// </summary>
[Trait("Suite", "Merge")]
[Trait("Priority", "P0")]
[Trait("Requirement", "AR-20")]
[Trait("Requirement", "AD-11")]
[Trait("Requirement", "AD-12")]
public sealed class WithdrawStepHarnessTests
{
    [Fact(Skip = "red: AC5 - InterleavingHarness generates no WithdrawStep yet")]
    public void The_sessions_the_PR_run_explores_include_withdrawals()
    {
        var kinds = Enumerable.Range(InterleavingPropertyTests.PrFirstSeed, InterleavingPropertyTests.PrBudget)
            .SelectMany(seed => InterleavingHarness.Generate(seed).Steps)
            .Select(step => step.GetType().Name)
            .ToHashSet(StringComparer.Ordinal);

        // Anchor: the harness generates the steps it already has, so the scan reads real sessions.
        Assert.Contains("DeliverStep", kinds);
        Assert.Contains("WithdrawStep", kinds);
    }
}
