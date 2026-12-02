namespace WotCompanion.Tests;

public static class SmokeTests
{
    public static void Register()
    {
        TestKit.Test("TestKit_Equal_Fails_On_Mismatch", async () =>
        {
            await TestKit.Throws<TestFailure>(() => { TestKit.Equal(1, 2); return Task.CompletedTask; });
        });
    }
}
