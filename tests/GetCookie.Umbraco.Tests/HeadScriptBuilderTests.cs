using GetCookie.Umbraco.Services;
using Xunit;

namespace GetCookie.Umbraco.Tests;

public class HeadScriptBuilderTests
{
    private const string DomainId = "1b4e28ba-2fa1-11d2-883f-0016d3cca427";

    [Fact]
    public void Prints_the_synchronous_loader_for_a_domain()
    {
        var tag = HeadScriptBuilder.Build(new GetCookieOptions { DomainId = DomainId }, preview: false);

        Assert.Equal(
            $"<script src=\"https://api.getcookies.co/api/v1/widget/loader.js?id={DomainId}\" data-platform=\"umbraco\" data-cfasync=\"false\" data-no-optimize=\"1\" data-no-defer=\"1\"></script>{Environment.NewLine}",
            tag);
        Assert.DoesNotContain(" async", tag);
        Assert.DoesNotContain(" defer", tag);
    }

    [Fact]
    public void Turns_blocking_and_uet_off_and_marks_preview()
    {
        var tag = HeadScriptBuilder.Build(
            new GetCookieOptions { DomainId = DomainId, EnableAutoBlocking = false, EnableUetConsentMode = false },
            preview: true);

        Assert.Contains(" data-blocking=\"off\"", tag);
        Assert.Contains(" data-uet=\"off\"", tag);
        Assert.Contains(" data-preview=\"true\"", tag);
    }

    [Fact]
    public void Appends_the_id_to_a_loader_url_with_a_query_and_escapes_it()
    {
        var tag = HeadScriptBuilder.Build(
            new GetCookieOptions { DomainId = "a&b\"c", LoaderUrl = " https://cdn.example/loader.js?v=2 " },
            preview: false);

        Assert.StartsWith("<script src=\"https://cdn.example/loader.js?v=2&amp;id=a%26b%22c\"", tag);
    }

    [Fact]
    public void Prints_the_packaged_standalone_banner_without_a_domain()
    {
        var tag = HeadScriptBuilder.Build(new GetCookieOptions(), preview: false);

        Assert.StartsWith("<script src=\"/App_Plugins/GetCookie/standalone-banner.min.js\" data-platform=\"umbraco\" data-show-branding=\"true\"", tag);
        Assert.Equal(HeadScriptBuilder.DefaultStandaloneBannerUrl, new GetCookieOptions().StandaloneBannerUrl);
    }

    [Fact]
    public void Falls_back_to_the_packaged_banner_when_the_url_is_blank()
    {
        var tag = HeadScriptBuilder.Build(new GetCookieOptions { StandaloneBannerUrl = " " }, preview: false);

        Assert.Contains(HeadScriptBuilder.DefaultStandaloneBannerUrl, tag);
    }

    [Fact]
    public void Prints_a_comment_when_standalone_mode_is_off()
    {
        var tag = HeadScriptBuilder.Build(new GetCookieOptions { StandaloneFreeMode = false }, preview: false);

        Assert.Equal("<!-- GetCookie: DomainId not configured -->", tag);
    }
}
