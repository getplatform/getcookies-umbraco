using Microsoft.AspNetCore.Razor.TagHelpers;

namespace GetCookie.Umbraco.TagHelpers;

/// <summary>
/// Tag helper for rendering GetCookie head scripts.
/// Usage: &lt;get-cookie-head /&gt;
/// </summary>
[HtmlTargetElement("get-cookie-head", TagStructure = TagStructure.WithoutEndTag)]
public sealed class GetCookieHeadTagHelper : TagHelper
{
    private readonly IGetCookieService _service;

    public GetCookieHeadTagHelper(IGetCookieService service)
    {
        _service = service;
    }

    /// <inheritdoc />
    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = null;
        var script = await _service.GetHeadScriptAsync();
        output.Content.SetHtmlContent(script);
    }
}
