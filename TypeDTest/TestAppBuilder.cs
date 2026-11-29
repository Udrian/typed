using Avalonia;
using Avalonia.Headless;

namespace TypeDTest;

public static class TestAppBuilder
{
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<Application>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}

public static class AvaloniaTestSession
{
    public static async Task Run(Action action)
    {
        using var session = HeadlessUnitTestSession.StartNew(typeof(TestAppBuilder));
        await session.Dispatch(action, CancellationToken.None);
    }
}
