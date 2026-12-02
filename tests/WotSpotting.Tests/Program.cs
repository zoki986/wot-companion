using WotSpotting.Tests;

SmokeTests.Register();
ApiClientTests.Register();
TopConfigSelectorTests.Register();
BundleTests.Register();

return await TestKit.RunAllAsync(args.FirstOrDefault());
