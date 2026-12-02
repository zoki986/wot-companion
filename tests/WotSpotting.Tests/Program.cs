using WotSpotting.Tests;

SmokeTests.Register();

return await TestKit.RunAllAsync(args.FirstOrDefault());
