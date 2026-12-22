using Portlotse.Core.AutoAttach;
using Portlotse.Core.Settings;

namespace Portlotse.Core.Demo;

/// <summary>Fixed settings for the screenshots (<c>--capture</c>).</summary>
public static class CaptureSettings
{
    /// <summary>
    /// One rule each for a device that is attached, one that is not connected, and one that is turned off. The rules do
    /// not attach anything, so the device list still shows every state.
    /// </summary>
    public static AppSettings Create(AppLanguage language)
    {
        var devices = FakeUsbipdClient.SampleDevices();
        AutoAttachRule RuleFor(string description) => AutoAttachRule.CreateFor(devices.Single(d => d.Description == description));

        return new AppSettings
        {
            Language = language,
            AutoAttachRules =
            [
                RuleFor("YubiKey OTP+FIDO+CCID"),
                RuleFor("USB-SERIAL CH340 (COM3)"),
                RuleFor("STM32 STLink") with { Enabled = false },
            ],
        };
    }
}
