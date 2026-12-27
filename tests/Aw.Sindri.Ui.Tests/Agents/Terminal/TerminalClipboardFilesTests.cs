using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Views.Terminal;

namespace Aw.Sindri.Ui.Tests.Agents.Terminal;

/// <summary>What a paste takes off the clipboard (issue 6083): a picture goes only when there is no text, so a text paste stays as it was.</summary>
[Lane(TestLane.Integration)]
public sealed class TerminalClipboardFilesTests
{
    [Theory]
    [InlineData("echo hi", 0)]
    [InlineData(null, 1)]
    public async Task Text_paste_is_unchanged_when_the_clipboard_also_holds_a_picture(string? text, int files)
    {
        _ = await HeadlessUnitTestSession.GetOrStartForAssembly(typeof(TerminalClipboardFilesTests).Assembly).Dispatch(
            async () =>
            {
                var window = new Window { Width = 100, Height = 100 };
                window.Show();
                try
                {
                    var clipboard = window.Clipboard!;
                    using var picture = new WriteableBitmap(new PixelSize(2, 2), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Opaque);
                    var data = new DataTransfer();
                    var item = new DataTransferItem();
                    item.Set(DataFormat.Bitmap, picture);
                    if (text is not null)
                    {
                        item.SetText(text);
                    }

                    data.Add(item);
                    await clipboard.SetDataAsync(data);

                    var taken = await TerminalFiles.OnClipboard(clipboard);

                    Assert.Equal(files, taken.Count);
                }
                finally
                {
                    window.Close();
                    Dispatcher.UIThread.RunJobs();
                }

                return true;
            },
            TestContext.Current.CancellationToken);
    }
}
