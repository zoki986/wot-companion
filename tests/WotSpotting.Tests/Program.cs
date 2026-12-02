using WotSpotting.Tests;

SmokeTests.Register();
ApiClientTests.Register();
TopConfigSelectorTests.Register();

return await TestKit.RunAllAsync(args.FirstOrDefault());
