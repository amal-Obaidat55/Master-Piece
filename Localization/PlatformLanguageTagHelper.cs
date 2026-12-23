using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Data.SqlClient;
using SpeakUp.Models;

namespace SpeakUp.Localization;

[HtmlTargetElement("html")]
[HtmlTargetElement("head")]
[HtmlTargetElement("body")]
public sealed class PlatformLanguageTagHelper(IFileVersionProvider assets, AdminStore admin) : TagHelper
{
    [HtmlAttributeNotBound, ViewContext]
    public ViewContext ViewContext { get; set; } = null!;

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var request = ViewContext.HttpContext.Request;
        var language = UiLanguage.Current(ViewContext.HttpContext);
        var arabic = language == "ar";

        if (output.TagName == "html")
        {
            output.Attributes.SetAttribute("lang", language);
            output.Attributes.SetAttribute("dir", arabic ? "rtl" : "ltr");
        }
        else if (output.TagName == "head")
        {
            var theme = "device";
            try
            {
                var settings = ViewContext.HttpContext.Items[typeof(AdminSettings)] as AdminSettings ?? admin.Settings("platform");
                theme = settings.Get("default-theme") switch { "Light" => "light", "Dark" => "dark", _ => "device" };
            }
            catch (SqlException) { }
            var appearance = new TagBuilder("script");
            appearance.Attributes["src"] = Versioned("/js/platform-appearance.js");
            appearance.Attributes["data-default-theme"] = theme;
            output.PostContent.AppendHtml(appearance);
            AppendStyle("/css/localization.css");
            AppendStyle("/css/page-loading.css");
            if (arabic) AppendScript("/js/locale-ar.js");
            AppendScript("/js/localization.js");
            AppendScript("/js/page-loading.js");
        }
        else if (!UiLanguage.FollowingInterview(ViewContext.HttpContext) &&
                 request.Path.Value?.EndsWith("/JobSeeker/InterviewRoom", StringComparison.OrdinalIgnoreCase) != true)
        {
            var preference = UiLanguage.Preference(ViewContext.HttpContext);
            var target = preference == "ar" ? "en" : "ar";
            var toggle = new TagBuilder("a");
            toggle.AddCssClass("platform-language");
            toggle.Attributes["lang"] = target;
            toggle.Attributes["hreflang"] = target;
            toggle.Attributes["translate"] = "no";
            toggle.Attributes["href"] = QueryHelpers.AddQueryString(request.PathBase + "/Language/Change",
                new Dictionary<string, string?> { ["language"] = target, ["returnUrl"] = request.PathBase + request.Path + request.QueryString });
            toggle.InnerHtml.Append(target == "ar" ? "العربية" : "English");
            output.PreContent.AppendHtml(toggle);
        }

        string Versioned(string path) => assets.AddFileVersionToPath(request.PathBase, request.PathBase + path);

        void AppendStyle(string path)
        {
            var style = new TagBuilder("link");
            style.Attributes["rel"] = "stylesheet";
            style.Attributes["href"] = Versioned(path);
            output.PostContent.AppendHtml(style.RenderSelfClosingTag());
        }

        void AppendScript(string path)
        {
            var script = new TagBuilder("script");
            script.Attributes["src"] = Versioned(path);
            script.Attributes["defer"] = "defer";
            output.PostContent.AppendHtml(script);
        }
    }
}
