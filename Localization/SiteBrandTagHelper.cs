using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using SpeakUp.Models;

namespace SpeakUp.Localization;

[HtmlTargetElement("span", Attributes = "class")]
[HtmlTargetElement("a", Attributes = "class")]
[HtmlTargetElement("title")]
public sealed class SiteBrandTagHelper(AdminStore admin) : TagHelper
{
    [ViewContext, HtmlAttributeNotBound] public ViewContext ViewContext { get; set; } = null!;

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        var isBrand = output.TagName == "span" && output.Attributes["class"]?.Value?.ToString()?
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("brandName") == true;
        var isBrandLink = output.TagName == "a" && output.Attributes["class"]?.Value?.ToString()?
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("brand") == true;
        if (!isBrand && !isBrandLink && output.TagName != "title") return;
        var http = ViewContext.HttpContext;
        if (http.Items[typeof(SiteBrandTagHelper)] is not string siteName)
        {
            siteName = admin.Settings("general").Get("siteName", "SpeakUp");
            http.Items[typeof(SiteBrandTagHelper)] = siteName;
        }
        if (isBrand) output.Content.SetContent(siteName);
        else if (isBrandLink)
        {
            if (output.Attributes["aria-label"] is { } label)
                output.Attributes.SetAttribute("aria-label", label.Value.ToString()!.Replace("SpeakUp", siteName, StringComparison.Ordinal));
        }
        else
        {
            var title = (await output.GetChildContentAsync()).GetContent();
            output.Content.SetContent(title.Replace("SpeakUp", siteName, StringComparison.Ordinal));
        }
    }
}
