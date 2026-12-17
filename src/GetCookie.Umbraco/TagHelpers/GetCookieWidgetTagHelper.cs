using Microsoft.AspNetCore.Razor.TagHelpers;

namespace GetCookie.Umbraco.TagHelpers;

/// <summary>
/// Renders nothing: the loader is printed by &lt;get-cookie-head /&gt; in the head section.
/// Kept so layouts written for earlier versions keep compiling.
/// </summary>
[HtmlTargetElement("get-cookie-widget", TagStructure = TagStructure.WithoutEndTag)]
public sealed class GetCookieWidgetTagHelper : TagHelper
{
    /// <inheritdoc />
    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.SuppressOutput();
    }
}
