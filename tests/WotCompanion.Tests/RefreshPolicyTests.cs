using WotCompanion.Web;
using static WotCompanion.Tests.TestKit;

namespace WotCompanion.Tests;

public static class RefreshPolicyTests
{
    private static readonly DateTime Now = new(2026, 12, 3, 12, 0, 0, DateTimeKind.Utc);
    private static DateTime Ago(double hours) => Now.AddHours(-hours);
    private static bool Should(DateTime? data, RunRecord? last, bool configured = true, bool running = false) =>
        RefreshPolicy.ShouldStart(Now, configured, running, data, last);

    public static void Register()
    {
        Test("Policy_Starts_When_No_Bundle", () =>
        {
            True(Should(null, null), "no bundle, no record → start");
            return Task.CompletedTask;
        });

        Test("Policy_Not_Configured_Or_Running", () =>
        {
            True(!Should(null, null, configured: false), "not configured");
            True(!Should(null, null, running: true), "already running");
            return Task.CompletedTask;
        });

        Test("Policy_Data_Age", () =>
        {
            True(!Should(Ago(23), null), "23 h old → wait");
            True(Should(Ago(24), null), "24 h old → start");
            return Task.CompletedTask;
        });

        Test("Policy_Failed_Backs_Off_Six_Hours", () =>
        {
            foreach (var outcome in new[] { RunOutcome.Failed, RunOutcome.Held })
            {
                True(!Should(Ago(30), new RunRecord(Ago(6), Ago(5), outcome, 1)), $"{outcome} 5 h ago → wait");
                True(Should(Ago(30), new RunRecord(Ago(8), Ago(7), outcome, 1)), $"{outcome} 7 h ago → start");
            }
            return Task.CompletedTask;
        });

        Test("Policy_Died_Run_Resumes_Then_Backs_Off", () =>
        {
            True(Should(null, new RunRecord(Ago(1), null, RunOutcome.Running, 2)), "died, 2 attempts → resume");
            True(!Should(null, new RunRecord(Ago(1), null, RunOutcome.Running, 3)), "died, 3 attempts → wait");
            True(Should(null, new RunRecord(Ago(7), null, RunOutcome.Running, 3)), "3 attempts, 7 h ago → start");
            return Task.CompletedTask;
        });

        Test("Policy_Begin_End_Counts_Attempts", () =>
        {
            Equal(1, RefreshPolicy.Begin(null, Now).Attempts);
            Equal(RunOutcome.Running, RefreshPolicy.Begin(null, Now).Outcome);
            Equal(2, RefreshPolicy.Begin(new RunRecord(Ago(2), null, RunOutcome.Running, 1), Now).Attempts);
            var ended = RefreshPolicy.End(RefreshPolicy.Begin(null, Now), Now.AddMinutes(7), RunOutcome.Ok);
            Equal(0, ended.Attempts);
            Equal(Now.AddMinutes(7), ended.EndedUtc);
            Equal(1, RefreshPolicy.Begin(ended, Now).Attempts);
            Equal(2, RefreshPolicy.Begin(RefreshPolicy.End(RefreshPolicy.Begin(null, Now), Now, RunOutcome.Failed), Now).Attempts);
            return Task.CompletedTask;
        });

        Test("RunRecordStore_Roundtrip_And_Corrupt", () =>
        {
            var file = Path.Combine(Directory.CreateTempSubdirectory("runs").FullName, "refresh-run.json");
            var store = new RunRecordStore(file);
            True(store.Load() is null, "missing → null");
            var r = new RunRecord(Ago(1), Now, RunOutcome.Held, 2);
            store.Save(r);
            Equal(r, store.Load());
            File.WriteAllText(file, "{bad");
            True(store.Load() is null, "corrupt → null");
            return Task.CompletedTask;
        });
    }
}
