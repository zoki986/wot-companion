using WotCompanion.Tests;

SmokeTests.Register();
ApiClientTests.Register();
TopConfigSelectorTests.Register();
BundleTests.Register();
ServerTests.Register();
RefreshPolicyTests.Register();
PlayerTests.Register();
AzureTests.Register();

return await TestKit.RunAllAsync(args.FirstOrDefault());
