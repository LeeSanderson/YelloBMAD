using Microsoft.Playwright;
using Xunit;

namespace Yello.Tests.Client;

/// <summary>
/// A failure that is not a refusal says so, in a real browser: a Board read that fails with a <c>5xx</c> or answers
/// something unreadable says Yello could not be reached and offers Try again, never the Space-boundary "Not available.";
/// a Board the Space refuses (<c>404</c>) still shows "Not available."; and a description read that fails says the
/// description could not be read, keeping "No description." for one that is really empty.
/// </summary>
/// <remarks>
/// The failing answer is the fake's held read released with another status (<c>HoldSpaceReadAsync</c>,
/// <c>ReleaseSpaceRead</c>). The copy is the story's recommended wording (Q7).
/// </remarks>
public sealed partial class DescriptionEditorTests
{
    private const string UnreachableCopy = "Yello could not be reached.";

    private const string UnreadableDescriptionCopy = "The description could not be read.";

    private const string NotAvailableHeading = "Not available.";

    private const string ServiceUnavailableBody = """{"type":"https://yello.example/problems/service-unavailable","title":"Service unavailable.","status":503}""";

    /// <summary>
    /// A Board read answered <c>503</c>, or <c>200</c> with a body that is not JSON, shows "Yello could not be reached." with
    /// Try again, and never the refusal page; Try again reads the Board.
    /// </summary>
    /// <param name="status">The failing answer's status.</param>
    /// <param name="body">Its body.</param>
    /// <returns>A task.</returns>
    [Theory(Skip = "red: AC10 - a 5xx or malformed Board answer renders the Space-boundary refusal page")]
    [InlineData(503, ServiceUnavailableBody)]
    [InlineData(200, "{ this is not json")]
    [Trait("Requirement", "UX-DR35")]
    [Trait("Requirement", "AD-3")]
    [Trait("Priority", "P2")]
    public async Task A_Board_read_that_fails_without_a_refusal_says_Yello_could_not_be_reached(int status, string body)
    {
        var api = OwnerSpace("owner");

        Seed(api, "Draft the brief");

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await api.InstallWithSyncAsync(page);

            var held = api.HoldSpaceReadAsync(Northwind, "/board");

            await page.GotoAsync(new Uri(surface.BaseAddress, ClientBoard().TrimStart('/')).ToString());
            await held.WaitAsync(TimeSpan.FromMilliseconds(Timeout), TestContext.Current.CancellationToken);
            api.ReleaseSpaceRead((status, body));

            await Assertions.Expect(page.GetByText(UnreachableCopy, new PageGetByTextOptions { Exact = true })).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });
            Assert.Equal(0, await page.GetByText(NotAvailableHeading, new PageGetByTextOptions { Exact = true }).CountAsync());

            await page.GetByRole(AriaRole.Button, new PageGetByRoleOptions { Name = TryAgain, Exact = true }).ClickAsync();

            await Assertions.Expect(page.Locator(Card, new PageLocatorOptions { HasText = "Draft the brief" })).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });
        }
    }

    /// <summary>
    /// The control: a Board the Space refuses (the fake has none for the Project, so it answers the boundary <c>404</c>)
    /// still shows "Not available.", and never the could-not-reach state.
    /// </summary>
    /// <returns>A task.</returns>
    /// <remarks>
    /// Green today, so it stands as a regression gate: the not-reachable state must never take over a refusal.
    /// </remarks>
    [Fact]
    [Trait("Requirement", "AD-3")]
    [Trait("Requirement", "UX-DR32")]
    [Trait("Priority", "P2")]
    public async Task A_Board_the_Space_refuses_still_shows_Not_available()
    {
        var api = OwnerSpace("owner");

        Seed(api, "Draft the brief");
        api.Boards.Remove((Northwind, Atlas));

        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            await api.InstallWithSyncAsync(page);
            await page.GotoAsync(new Uri(surface.BaseAddress, ClientBoard().TrimStart('/')).ToString());

            await Assertions.Expect(page.Locator("#app h1")).ToHaveTextAsync(NotAvailableHeading, new LocatorAssertionsToHaveTextOptions { Timeout = Timeout });
            Assert.Equal(0, await page.GetByText(UnreachableCopy).CountAsync());
        }
    }

    /// <summary>
    /// A Viewer's description read that fails says "The description could not be read." with Try again, not "No
    /// description."; Try again reads it, and an empty description then says "No description.".
    /// </summary>
    /// <returns>A task.</returns>
    [Fact(Skip = "red: AC10 - a failed description read renders as an empty description")]
    [Trait("Requirement", "UX-DR35")]
    [Trait("Requirement", "X-9")]
    [Trait("Priority", "P2")]
    public async Task A_description_read_that_fails_says_so_and_an_empty_one_says_No_description()
    {
        var api = OwnerSpace("viewer");
        var taskId = Seed(api, "Draft the brief");
        var (context, page) = await surface.OpenAsync(EnglishLocale);

        await using (context)
        {
            var held = api.HoldSpaceReadAsync(Northwind, "/description");

            await OpenPanelAsync(api, page, taskId);
            await held.WaitAsync(TimeSpan.FromMilliseconds(Timeout), TestContext.Current.CancellationToken);
            api.ReleaseSpaceRead((503, ServiceUnavailableBody));

            var region = page.Locator($"{Dialog} {Region}");

            await Assertions.Expect(region.GetByText(UnreadableDescriptionCopy, new LocatorGetByTextOptions { Exact = true })).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });
            Assert.Equal(0, await region.GetByText(EmptyCopy, new LocatorGetByTextOptions { Exact = true }).CountAsync());

            await region.GetByRole(AriaRole.Button, new LocatorGetByRoleOptions { Name = TryAgain, Exact = true }).ClickAsync();

            await Assertions.Expect(region.GetByText(EmptyCopy, new LocatorGetByTextOptions { Exact = true })).ToBeVisibleAsync(new LocatorAssertionsToBeVisibleOptions { Timeout = Timeout });
        }
    }
}
