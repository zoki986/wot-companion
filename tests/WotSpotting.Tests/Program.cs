using WotSpotting.Tests;

SmokeTests.Register();
ApiClientTests.Register();

return await TestKit.RunAllAsync(args.FirstOrDefault());
