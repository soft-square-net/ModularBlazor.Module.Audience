using soft.square.net.WebApi.Modules.Audience.Admin.Pages;

namespace soft.square.net.WebApi.Modules.Audience.Admin.Tests;

/// <summary>The admin pages against a fake API (bUnit): counts, the list, erasing only after a second click, the consent log, both languages.</summary>
public sealed class AdminPagesTests : AudienceTestContext
{
    private IRenderedComponent<T> Loaded<T>(string selector) where T : Microsoft.AspNetCore.Components.IComponent
    {
        var cut = Render<T>();
        cut.WaitForAssertion(() => cut.FindAll(selector).ShouldNotBeEmpty());
        return cut;
    }

    [Fact]
    public void The_overview_shows_the_counts_and_no_addresses()
    {
        var cut = Loaded<Overview>("#au-newsletter");

        cut.Find("#au-newsletter").TextContent.ShouldBe("4");
        cut.Find("#au-adid").TextContent.ShouldBe("2");
        cut.Find("#au-pending").TextContent.ShouldBe("2");
        cut.Markup.ShouldNotContain("@example.com");
    }

    [Fact]
    public void The_overview_says_what_the_next_retention_run_would_delete_and_names_no_one()
    {
        var cut = Loaded<Overview>("#au-retention");

        var text = cut.Find("#au-retention").TextContent;
        text.ShouldContain("3");
        text.ShouldContain("9");
        text.ShouldContain("2024-12-10");
        cut.Markup.ShouldNotContain("@example.com");
    }

    [Fact]
    public void The_export_is_one_email_column_behind_a_download_link_made_on_demand()
    {
        var cut = Loaded<Overview>("#au-newsletter");
        cut.FindAll("#au-download").ShouldBeEmpty();

        cut.Find("#au-export").Click();

        cut.WaitForAssertion(() => cut.FindAll("#au-download").ShouldNotBeEmpty());
        var link = cut.Find("#au-download");
        link.GetAttribute("download").ShouldBe("newsletter.csv");
        Uri.UnescapeDataString(link.GetAttribute("href")!).ShouldBe("data:text/csv;charset=utf-8,email\r\na@example.com\r\nb@example.com\r\n");
    }

    [Fact]
    public void The_readers_page_lists_readers_and_passes_search_and_status()
    {
        var cut = Loaded<Readers>(".au-table tbody tr");
        cut.FindAll(".au-table tbody tr").Count.ShouldBe(2);

        cut.Find("input[type=search]").Change("ada");
        cut.Find("select").Change("Confirmed");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Api.Calls.ShouldContain(c => c.Path.Contains("search=ada") && c.Path.Contains("status=Confirmed")));
    }

    [Fact]
    public void Erasing_needs_a_second_click_and_removes_the_reader_from_the_list()
    {
        var cut = Loaded<Readers>(".au-table tbody tr");

        cut.FindAll(".au-erase")[0].Click();
        Api.Calls.ShouldNotContain(c => c.Method == "DELETE");
        cut.FindAll(".au-erase-yes").Count.ShouldBe(1);

        cut.Find(".au-erase-yes").Click();

        cut.WaitForAssertion(() => cut.FindAll(".au-table tbody tr").Count.ShouldBe(1));
        Api.Calls.ShouldContain(("DELETE", "/api/audience/subscribers/11111111-1111-1111-1111-111111111111"));
    }

    [Fact]
    public void Cancel_leaves_the_reader_and_calls_nothing()
    {
        var cut = Loaded<Readers>(".au-table tbody tr");
        cut.FindAll(".au-erase")[0].Click();
        cut.FindAll("button").First(b => b.TextContent == "Cancel").Click();

        cut.FindAll(".au-erase-yes").ShouldBeEmpty();
        Api.Calls.ShouldNotContain(c => c.Method == "DELETE");
    }

    [Fact]
    public void A_refused_erase_shows_the_permission_message_and_keeps_the_reader()
    {
        Api.EraseStatus = System.Net.HttpStatusCode.Forbidden;
        var cut = Loaded<Readers>(".au-table tbody tr");
        cut.FindAll(".au-erase")[0].Click();
        cut.Find(".au-erase-yes").Click();

        cut.WaitForAssertion(() => cut.Find(".au-error").TextContent.ShouldContain("audience.manage"));
        cut.FindAll(".au-table tbody tr").Count.ShouldBe(2);
    }

    [Fact]
    public void The_consent_log_shows_kind_event_and_wording_and_never_an_address()
    {
        var cut = Loaded<Consents>(".au-table tbody tr");

        var row = cut.Find(".au-table tbody tr").TextContent;
        row.ShouldContain("Ad ID");
        row.ShouldContain("Granted");
        row.ShouldContain("2026-12-draft-1");
        cut.Markup.ShouldNotContain("@");
        cut.Find(".au-id").TextContent.ShouldBe("11111111");
    }

    [Fact]
    public void The_pages_speak_Arabic_for_an_Arabic_user()
    {
        InCulture("ar", () =>
        {
            var cut = Loaded<Readers>(".au-table tbody tr");
            cut.Markup.ShouldContain("حذف");
            cut.Markup.ShouldContain("بحث");
            cut.Markup.ShouldContain("مؤكَّد");
        });
    }

    [Fact]
    public void Every_english_text_the_pages_use_has_an_Arabic_translation()
    {
        var ar = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "WebApi.Modules.Audience.Admin", "i18n", "ar.json")))
            .RootElement.EnumerateObject().Select(p => p.Name).ToHashSet();
        var source = Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "WebApi.Modules.Audience.Admin"), "*.razor", SearchOption.AllDirectories)
            .Concat(Directory.GetFiles(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "src", "WebApi.Modules.Audience.Admin"), "*.cs"))
            .SelectMany(f => System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(f), @"L\[""([^""]*)"""))
            .Select(m => m.Groups[1].Value).Distinct().ToList();

        source.ShouldNotBeEmpty();
        source.Where(t => !ar.Contains(t)).ShouldBe([], "texts without an Arabic translation");
    }
}
