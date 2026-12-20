using System.Collections.Generic;
using System.Globalization;
using Microsoft.Extensions.Options;
using VK.Blocks.Testing;
using VK.Blocks.Validation;
using VK.Blocks.Validation.Localization.Internal;
using Xunit;

namespace VK.Blocks.Validation.Localization.UnitTests.Internal;

public sealed class VKValidationLocalizerTests : VKUnitTestBase<VKValidationLocalizerTests>
{

    [Fact]
    public void Localize_WithExactCultureMatch_ShouldTranslateMessage()
    {
        var options = new VKValidationLocalizationOptions
        {
            DefaultCulture = "en-US",
            Translations = new Dictionary<string, IDictionary<string, string>>
            {
                ["zh-CN"] = new Dictionary<string, string>
                {
                    [VKValidationCodes.Required] = "{0} 是必填项。"
                }
            }
        };

        var localizer = new VKValidationLocalizer(options);
        var result = localizer.Localize(VKValidationCodes.Required, "Field is required.", new CultureInfo("zh-CN"), "邮箱");

        Assert.Equal("邮箱 是必填项。", result);
    }

    [Fact]
    public void Localize_WithParentCultureFallback_ShouldTranslateMessage()
    {
        var options = new VKValidationLocalizationOptions
        {
            DefaultCulture = "en-US",
            Translations = new Dictionary<string, IDictionary<string, string>>
            {
                ["zh"] = new Dictionary<string, string>
                {
                    [VKValidationCodes.Required] = "{0} 不能为空。"
                }
            }
        };

        var localizer = new VKValidationLocalizer(options);
        // "zh-HK" fallback to "zh"
        var result = localizer.Localize(VKValidationCodes.Required, "Field is required.", new CultureInfo("zh-HK"), "密码");

        Assert.Equal("密码 不能为空。", result);
    }

    [Fact]
    public void Localize_WhenNoMatch_ShouldFallbackToDefaultMessage()
    {
        var options = new VKValidationLocalizationOptions();
        var localizer = new VKValidationLocalizer(options);

        var result = localizer.Localize("Unknown.Code", "Default error for {0}.", new CultureInfo("fr-FR"), "Field");

        Assert.Equal("Default error for Field.", result);
    }
}
