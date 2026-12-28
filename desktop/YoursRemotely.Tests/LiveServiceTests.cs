using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using YoursRemotely.Core;
using Xunit;

namespace YoursRemotely.Tests;

public sealed class LiveServiceTests
{
    private sealed class ServiceFact : FactAttribute
    {
        public ServiceFact(bool mail = false)
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("YR_TEST_ORIGIN")))
                Skip = "Set YR_TEST_ORIGIN to a running development stack";
            else if (mail && (Environment.GetEnvironmentVariable("APP_ENV") != "test" ||
                string.IsNullOrEmpty(Environment.GetEnvironmentVariable("YR_MAILBOX"))))
                Skip = "Requires a private test mailbox";
        }
    }

    private static Uri LocalTestOrigin(string value)
    {
        var uri = DeviceApi.Origin(value);
        if (uri.Host is not ("localhost" or "127.0.0.1"))
            throw new InvalidOperationException("Live tests require an isolated loopback service");
        return uri;
    }

    [Fact]
    public void SyntheticAccountsAreRestrictedToLocalServices()
    {
        Assert.Throws<InvalidOperationException>(() => LocalTestOrigin("https://service.example.invalid"));
        Assert.Equal("https", LocalTestOrigin("https://127.0.0.1:5173").Scheme);
        Assert.Equal("http", LocalTestOrigin("http://localhost:5173").Scheme);
    }

    [ServiceFact(mail: true)]
    public async Task NativeSignupVerificationRecoveryAndSignOutEverywhere()
    {
        var origin = LocalTestOrigin(Environment.GetEnvironmentVariable("YR_TEST_ORIGIN")!);
        var mailbox = Environment.GetEnvironmentVariable("YR_MAILBOX")!;
        Assert.True(Path.IsPathFullyQualified(mailbox) && Directory.Exists(mailbox));
        using var api = new DeviceApi(origin.GetLeftPart(UriPartial.Authority));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var ct = timeout.Token;
        var handle = "mail_" + Guid.NewGuid().ToString("N")[..16];
        var password = Guid.NewGuid().ToString("N");
        var email = handle + "@example.invalid";

        async Task<string> Code(string purpose)
        {
            while (true)
            {
                foreach (var file in Directory.EnumerateFiles(mailbox, "*.eml"))
                {
                    if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out _)) continue;
                    string[] lines;
                    try { lines = await File.ReadAllLinesAsync(file, ct); }
                    catch (IOException) { continue; }
                    if (lines.Length > 5 && lines[0] == "To: " + email &&
                        lines[1].StartsWith("Subject: Yours Remotely - " + purpose, StringComparison.Ordinal)
                        && lines[5].Length == (purpose == "Password reset" ? 20 : 16)
                        && lines[5].All(char.IsAsciiHexDigit)) return lines[5];
                }
                await Task.Delay(150, ct);
            }
        }

        var device = await api.RegisterAsync(handle, password, "My computer", "en", email, ct);
        try
        {
            Assert.Empty(device.Permissions);
            Assert.Equal(new EmailState(false, true), await api.EmailAsync(device, ct));
            await api.VerifyEmailAsync(device, await Code("Email verification"), ct);
            Assert.Equal(new EmailState(true, false), await api.EmailAsync(device, ct));
            await api.UpdateAsync(device, ["message"], [], ct);
            var other = await api.EnrollAsync(handle, password, "My computer", ct);
            Assert.Equal("My computer (2)", other.Label);
            Assert.Empty(other.Permissions);
            await api.RecoverAsync(email, ct);
            var code = await Code("Password reset");
            await api.RecoverAsync(email, ct); // The first email must still work.
            var next = Guid.NewGuid().ToString("N");
            await api.ResetAsync(email, code, next, ct);
            var previous = password;
            password = next;
            Assert.Equal(422, (await Assert.ThrowsAsync<ServiceException>(() => api.ResetAsync(email, code, next, ct))).Status);
            Assert.Equal(401, (await Assert.ThrowsAsync<ServiceException>(() => api.EnrollAsync(handle, previous, "Test", ct))).Status);
            foreach (var retired in new[] { device, other })
            {
                Assert.Equal(401, (await Assert.ThrowsAsync<ServiceException>(() => api.EmailAsync(retired, ct))).Status);
                Assert.Equal(401, (await Assert.ThrowsAsync<ServiceException>(() => api.ProfileAsync(retired, ct))).Status);
            }
            var fresh = await api.EnrollAsync(handle, password, "My computer", ct);
            Assert.Empty(fresh.Permissions);
            Assert.Equal(new EmailState(true, false), await api.EmailAsync(fresh, ct));
            await api.LogoutAllAsync(fresh, password, ct);
            Assert.Equal(401, (await Assert.ThrowsAsync<ServiceException>(() => api.ProfileAsync(fresh, ct))).Status);
        }
        finally
        {
            // Only cleanup uses a browser session. All actions above use the native client.
            using var cleanup = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
                { BaseAddress = new Uri(origin, "api/v1/"), Timeout = TimeSpan.FromSeconds(8) };
            cleanup.DefaultRequestHeaders.Add("X-Yours-Remotely-Client", "1");
            using var login = await cleanup.PostAsJsonAsync("auth/login", new { handle, password });
            login.EnsureSuccessStatusCode();
            await DeleteTestAccount(cleanup, password);
        }
    }

    private static async Task DeleteTestAccount(HttpClient owner, string password)
    {
        // The development proxy needs a known content length for DELETE.
        using var deletion = new HttpRequestMessage(HttpMethod.Delete, "me")
        {
            Content = new StringContent(JsonSerializer.Serialize(new { password }), System.Text.Encoding.UTF8, "application/json")
        };
        using var deleted = await owner.SendAsync(deletion);
        deleted.EnsureSuccessStatusCode();
    }

    private static async Task WithAccount(
        Func<HttpClient, HttpClient, DeviceApi, string, string, CancellationToken, Task> scenario)
    {
        var origin = Environment.GetEnvironmentVariable("YR_TEST_ORIGIN")!;
        var endpoint = new Uri(LocalTestOrigin(origin), "api/v1/");
        HttpClient Session()
        {
            var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false }) { BaseAddress = endpoint };
            client.DefaultRequestHeaders.Add("X-Yours-Remotely-Client", "1");
            return client;
        }

        using var owner = Session();
        using var guest = Session();
        using var api = new DeviceApi(origin);
        // The catalog case crosses the Windows/WSL boundary for over 70 HTTP operations.
        // Preserve the production transport and heartbeat timeouts for each operation.
        using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(120));
        var ct = timer.Token;
        var handle = "cs_" + Guid.NewGuid().ToString("N")[..16];
        var password = Guid.NewGuid().ToString("N");
        var first = await api.RegisterAsync(handle, password, "My computer", "en", ct: ct);
        using var signIn = await owner.PostAsJsonAsync("auth/login", new { handle, password }, ct);
        signIn.EnsureSuccessStatusCode();
        try
        {
            var profile = await owner.GetFromJsonAsync<JsonElement>("me", ct);
            Assert.Equal(first.Id, profile.GetProperty("devices")[0].GetProperty("id").GetString());
            Assert.Equal(new EmailState(false, false), await api.EmailAsync(first, ct));
            await api.RevokeAsync(first, ct);
            var revoked = await Assert.ThrowsAsync<ServiceException>(() => api.EmailAsync(first, ct));
            Assert.Equal(401, revoked.Status);
            await scenario(owner, guest, api, handle, password, ct);
        }
        finally { await DeleteTestAccount(owner, password); }
    }

    [ServiceFact]
    public Task ReceiveAndCompleteGuestInteractionUsingTheRealDeviceClient() =>
        WithAccount(async (owner, guest, api, handle, password, ct) =>
        {
            var device = await api.EnrollAsync(handle, password, "Receiver", ct);
            Assert.Empty(device.Permissions);
            await api.UpdateAsync(device, ["message"], [], ct);
            device = device with { Permissions = ["message"] };
            await api.UpdateAsync(device, ["message", "quiz"], device.Permissions, ct);
            var conflict = await Assert.ThrowsAsync<ServiceException>(() => api.UpdateAsync(device, [], device.Permissions, ct));
            Assert.Equal(409, conflict.Status);
            var profileData = await api.ProfileAsync(device, ct);
            Assert.Equal(handle, profileData.Handle);
            Assert.Empty((await api.ContactsAsync(device, ct)).Connections);
            Assert.NotEmpty((await api.ActivityAsync(device, ct)).Audit);
            var presetId = await api.SavePresetAsync(device, null, "Simple", ["message"], ct);
            var preset = Assert.Single((await api.PresetsAsync(device, ct)).Presets);
            Assert.Equal(presetId, preset.Id);
            var groupId = await api.CreateGroupAsync(device, "Team", ct);
            Assert.Equal(groupId, Assert.Single((await api.GroupsAsync(device, ct)).Groups).Id);
            var url = await api.IssueInvitationAsync(device, groupId, "Join", null, 2, ct);
            Assert.True(new Uri(url).AbsolutePath == "/invite");
            async Task<Handoff> HandoffFrom(string route, object fields)
            {
                using var prepare = await guest.PostAsJsonAsync(route, fields, ct);
                prepare.EnsureSuccessStatusCode();
                var code = (await prepare.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("code").GetString();
                var launch = DesktopLaunch.Parse(["--invite", "yours-remotely://invite/" + code]);
                Assert.NotNull(launch);
                var result = await api.RedeemAsync(launch, ct);
                var replay = await Assert.ThrowsAsync<ServiceException>(() => api.RedeemAsync(launch, ct));
                Assert.Equal(410, replay.Status);
                return result;
            }
            var social = Assert.IsType<SocialInvitation>(await HandoffFrom("invitations/handoff",
                new { token = new Uri(url).Fragment[1..] }));
            Assert.Equal("Team", social.Group);
            var invitation = Assert.Single((await api.InvitationsAsync(device, ct)).Invitations);
            await api.RemoveAsync(device, AccountItem.Invitation, invitation.Id, ct);
            var withdrawn = await Assert.ThrowsAsync<ServiceException>(() => api.AcceptInvitationAsync(device, social, ct));
            Assert.Equal(410, withdrawn.Status);
            await api.RemoveAsync(device, AccountItem.Group, groupId, ct);
            var links = await api.LinksAsync(device, ct);
            var guestUrl = await api.IssueOpenLinkAsync(device, "Office", preset.Permissions, links.SafetyRevision, null, null, ct: ct);
            Assert.True(new Uri(guestUrl).AbsolutePath == "/guest");
            var permanent = Assert.Single((await api.LinksAsync(device, ct)).Links);
            Assert.Null(permanent.ExpiresAt);
            await api.SavePresetAsync(device, preset, "Quizzes", ["quiz"], ct);
            Assert.Equal(["message"], Assert.Single((await api.LinksAsync(device, ct)).Links).Permissions);
            await api.RemoveAsync(device, AccountItem.Preset, presetId, ct);
            await api.RemoveAsync(device, AccountItem.Link, permanent.Id, ct);
            using var share = await owner.PostAsJsonAsync("links", new
            {
                delivery = "automatic", safetyRevision = (await owner.GetFromJsonAsync<JsonElement>("me", ct)).GetProperty("safetyRevision").GetInt64(),
                label = "Browser", deviceId = device.Id, permissions = new[] { "message" }, expiresIn = 600, singleUse = true,
            }, ct);
            share.EnsureSuccessStatusCode();
            var link = new Uri((await share.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("url").GetString()!);
            Assert.True(new Uri(owner.BaseAddress!, "/guest").GetLeftPart(UriPartial.Path) == link.GetLeftPart(UriPartial.Path)
            && link.Query.Length == 0, "The service returned a link outside the expected guest route");
            var token = link.Fragment[1..];
            using var join = await guest.PostAsJsonAsync("guest/access", new { token }, ct);
            join.EnsureSuccessStatusCode();
            guest.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await join.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString());
            var alias = Assert.IsType<GuestAccess>(await HandoffFrom("guest/handoff", new { }));
            var visit = await api.GuestAsync(alias, ct);
            Assert.Equal(["message"], visit.Permissions);
            var gate = new ConsentGate(Catalog.Load(), device.Id, device.Expires, device.Permissions);
            var arrival = new TaskCompletionSource<Invitation>(TaskCreationOptions.RunContinuationsAsynchronously);
            var empty = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            async Task ReadFrames()
            {
                await foreach (var frame in api.ReceiveAsync(device, ct))
                {
                    gate.Apply(frame, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                    if (gate.Active.Count > 0) arrival.TrySetResult(gate.Active.Single());
                    else if (arrival.Task.IsCompleted)
                    {
                        empty.TrySetResult();
                        break;
                    }
                }
            }

            var listen = ReadFrames();
            while (!(await guest.GetFromJsonAsync<JsonElement>("guest/session", ct)).GetProperty("online").GetBoolean())
            {
                if (listen.IsCompleted) await listen;
                await Task.Delay(80, ct);
            }
            using var request = await guest.PostAsJsonAsync("requests", new
            {
                requestId = Guid.NewGuid().ToString("N"), kind = "message", duration = 10, config = new { text = "Cześć!" },
            }, ct);
            request.EnsureSuccessStatusCode();
            await Task.WhenAny(arrival.Task, listen);
            if (listen.IsFaulted) await listen;
            var incoming = await arrival.Task.WaitAsync(ct);
            Assert.Equal("Browser", incoming.Grant.Sender);
            Assert.Equal("Cześć!", incoming.Request.Config.GetProperty("text").GetString());
            foreach (var (action, state) in new[] { ("claim","accepted"), ("start","executing"), ("complete","completed") })
            {
                var response = await api.DecideAsync(device, incoming.Request, action, ct: ct);
                Assert.Equal(state, response.Status);
            }
            await empty.Task.WaitAsync(ct);
            await listen;
            var panel = await guest.GetFromJsonAsync<JsonElement>("guest/session", ct);
            Assert.Equal("completed", panel.GetProperty("requests")[0].GetProperty("status").GetString());
            var secondPanel = await api.GuestAsync(alias, ct);
            Assert.Equal(visit.SessionId, secondPanel.SessionId);
            Assert.Equal("completed", Assert.Single(secondPanel.Requests).Status);
            Assert.False(secondPanel.CanSend);
            Assert.Equal("Receiver", gate.ServerLabel);
            Assert.Equal(new[] { "message", "quiz" }, gate.ServerPermissions);
            var stop = await api.SafetyAsync(device, "emergency_stop", ct);
            Assert.True(stop.Paused && stop.LinksSuspended);
            var noVisit = await Assert.ThrowsAsync<ServiceException>(() => api.GuestAsync(alias, ct));
            Assert.Equal(410, noVisit.Status);
            var failed = await Assert.ThrowsAsync<ServiceException>(() => api.SafetyAsync(device, "resume", ct, stop.SafetyRevision - 1));
            Assert.Equal("safety_changed", failed.Code);
            var resume = await api.SafetyAsync(device, "resume", ct, stop.SafetyRevision);
            Assert.False(resume.Paused);
            Assert.True(resume.LinksSuspended);
            await api.RevokeAsync(device, ct);
            using var revoked = await guest.GetAsync("guest/session", ct);
            Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        });

    // Protocol test. The separate Playground and native acceptance suites exercise the controls and effects.
    [ServiceFact]
    public Task EveryCatalogModuleRoundTripsAcrossALiveSocketWithOnlyItsPermittedResult() =>
        WithAccount(async (owner, guest, api, handle, password, ct) =>
        {
            var catalog = Catalog.Load();
            var policy = catalog.Interactions.Keys.ToArray();
            var profile = await owner.GetFromJsonAsync<JsonElement>("me", ct);
            using var optIn = await owner.PatchAsJsonAsync("me", new
            {
                displayName = "Sample", locale = "pl", rewardsEnabled = true,
                safetyRevision = profile.GetProperty("safetyRevision").GetInt64()
            }, ct);
            optIn.EnsureSuccessStatusCode();
            var device = await api.EnrollAsync(handle, password, "Catalog", ct);
            Assert.Empty(device.Permissions);
            await api.UpdateAsync(device, policy, [], ct);
            device = device with { Permissions = policy };
            using var share = await owner.PostAsJsonAsync("links", new
            {
                delivery = "automatic", safetyRevision = (await owner.GetFromJsonAsync<JsonElement>("me", ct)).GetProperty("safetyRevision").GetInt64(),
                label = "Examples", deviceId = device.Id, permissions = policy, expiresIn = 600,
                singleUse = false, maxRequests = policy.Length
            }, ct);
            share.EnsureSuccessStatusCode();
            var url = (await share.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("url").GetString()!;
            using var visit = await guest.PostAsJsonAsync("guest/access", new { token = new Uri(url).Fragment[1..] }, ct);
            visit.EnsureSuccessStatusCode();
            guest.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await visit.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString());

            var gate = new ConsentGate(catalog, device.Id, device.Expires, policy);
            var inbox = Channel.CreateBounded<Delivery>(1);
            using var stream = CancellationTokenSource.CreateLinkedTokenSource(ct);
            async Task Listen()
            {
                var seen = new HashSet<string>();
                await foreach (var frame in api.ReceiveAsync(device, stream.Token))
                {
                    gate.Apply(frame, DateTimeOffset.UtcNow.ToUnixTimeSeconds());
                    foreach (var delivery in frame.Data.Requests)
                    {
                        if (!seen.Add(delivery.Id)) continue;
                        Assert.True(gate.IsCurrent(delivery.Id, delivery.Generation), $"Rejected {delivery.Kind} delivery");
                        await inbox.Writer.WriteAsync(delivery, stream.Token);
                    }
                }
            }

            var listener = Listen();
            try
            {
                while (!(await guest.GetFromJsonAsync<JsonElement>("guest/session", ct)).GetProperty("online").GetBoolean())
                {
                    if (listener.IsCompleted) await listener;
                    await Task.Delay(80, ct);
                }
                foreach (var (kind, module) in catalog.Interactions)
                {
                    var config = module.Examples["pl"];
                    using var response = await guest.PostAsJsonAsync("requests", new
                    {
                        requestId = Guid.NewGuid().ToString("N"), kind, duration = module.Duration.Default, config
                    }, ct);
                    response.EnsureSuccessStatusCode();
                    var summary = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
                    var arriving = inbox.Reader.ReadAsync(ct).AsTask();
                    if (await Task.WhenAny(arriving, listener) == listener) await listener;
                    var delivery = await arriving;
                    Assert.Equal(summary.GetProperty("id").GetString(), delivery.Id);
                    Assert.Equal(kind == "random", delivery.Randomized);
                    if (kind != "random") Assert.Equal(kind, delivery.Kind);
                    Assert.True(JsonElement.DeepEquals(catalog.Interactions[delivery.Kind].Examples["pl"], delivery.Config));
                    Assert.Equal("accepted", (await api.DecideAsync(device, delivery, "claim", ct: ct)).Status);
                    Assert.Equal("executing", (await api.DecideAsync(device, delivery, "start", ct: ct)).Status);
                    object result = kind switch
                    {
                        "quiz" => new { index = config.GetProperty("answer").GetInt32() },
                        "choice" => new { index = 0 },
                        "click" => new { count = config.GetProperty("target").GetInt32() },
                        _ => new { }
                    };
                    Assert.Equal("completed", (await api.DecideAsync(device, delivery, "complete", result, ct)).Status);
                    var state = await guest.GetFromJsonAsync<JsonElement>("guest/session", ct);
                    var completed = state.GetProperty("requests").EnumerateArray()
                        .Single(item => item.GetProperty("id").GetString() == delivery.Id);
                    Assert.Equal("completed", completed.GetProperty("status").GetString());
                    object expected = kind switch
                    {
                        "quiz" => new { index = config.GetProperty("answer").GetInt32(), correct = true },
                        "points" => new { awarded = config.GetProperty("amount").GetInt32() },
                        "random" => new { selected = delivery.Kind },
                        _ => result
                    };
                    Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(expected), completed.GetProperty("result")),
                        $"Unexpected {kind} result");
                }
            }
            finally
            {
                await stream.CancelAsync();
                try { await listener; }
                catch (OperationCanceledException) when (stream.IsCancellationRequested) { }
            }
            var rewards = await owner.GetFromJsonAsync<JsonElement>("rewards", ct);
            Assert.Equal(catalog.Interactions["points"].Examples["pl"].GetProperty("amount").GetInt32(),
                rewards.GetProperty("balance").GetInt32());
            var item = (await api.ActivityAsync(device, ct)).Interactions.First();
            Assert.NotNull(item.GuestId);
            await api.ReportAsync(device, item.Id, "harassment", ReportProtection.RevokeLink, ct);
            using var closed = await guest.GetAsync("guest/session", ct);
            Assert.Equal(HttpStatusCode.Gone, closed.StatusCode);
            guest.DefaultRequestHeaders.Authorization = null;
            using var repeated = await guest.PostAsJsonAsync("guest/access", new { token = new Uri(url).Fragment[1..] }, ct);
            Assert.Equal(HttpStatusCode.Gone, repeated.StatusCode);
        });
}
