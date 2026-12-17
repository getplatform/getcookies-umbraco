using Microsoft.AspNetCore.Razor.TagHelpers;

namespace GetCookie.Umbraco.TagHelpers;

/// <summary>
/// Tag helper for rendering cookie declaration.
/// Usage: &lt;get-cookie-declaration language="en" /&gt;
/// </summary>
[HtmlTargetElement("get-cookie-declaration", TagStructure = TagStructure.WithoutEndTag)]
public sealed class GetCookieDeclarationTagHelper : TagHelper
{
    private readonly ICookieDeclarationService _service;

    public GetCookieDeclarationTagHelper(ICookieDeclarationService service)
    {
        _service = service;
    }

    /// <summary>
    /// Optional language code for the declaration (e.g., "en", "de", "fr").
    /// If not specified, uses the default language from configuration.
    /// </summary>
    [HtmlAttributeName("language")]
    public string? Language { get; set; }

    /// <inheritdoc />
    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = null;
        var html = await _service.RenderDeclarationHtmlAsync(Language);
        output.Content.SetHtmlContent(html);
    }
}
