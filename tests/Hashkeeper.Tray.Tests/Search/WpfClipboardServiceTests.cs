using System.IO;
using System.Windows;
using Hashkeeper.Tray.Services.Clipboard;

namespace Hashkeeper.Tray.Tests.Search;

/// <summary>
/// HK-42: what goes to the clipboard. Checks the data object only, so the test does not depend on
/// the real Windows clipboard (shared with other apps and not always available on CI).
/// </summary>
public class WpfClipboardServiceTests
{
    [Fact]
    public void SensitiveText_IsMarkedToStayOutOfHistoryAndCloud()
    {
        var data = WpfClipboardService.CreateSensitiveDataObject("s3cret");

        Assert.Equal("s3cret", data.GetText(TextDataFormat.UnicodeText));
        Assert.Equal(0, ReadDword(data, WpfClipboardService.CanIncludeInHistoryFormat));
        Assert.Equal(0, ReadDword(data, WpfClipboardService.CanUploadToCloudFormat));
        Assert.True(data.GetDataPresent(WpfClipboardService.ExcludeFromMonitorsFormat));
    }

    private static int ReadDword(DataObject data, string format)
    {
        var stream = Assert.IsType<MemoryStream>(data.GetData(format));
        return BitConverter.ToInt32(stream.ToArray());
    }
}
