using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Interaction.Core;
using Xunit;

namespace Interaction.Tests;

public sealed class LiveServiceTests
{
    private sealed class ServiceFact : FactAttribute
    {
        public ServiceFact()
        {
            if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("IP_TEST_ORIGIN")))
                Skip = "Set IP_TEST_ORIGIN to a running development stack";
        }
    }

    [ServiceFact]
    public async Task ReceiveAndCompleteGuestInteractionUsingTheRealDeviceClient()
    {
        var origin = Environment.GetEnvironmentVariable("IP_TEST_ORIGIN")!;
        using var owner = new HttpClient { BaseAddress = new Uri(DeviceApi.Origin(origin), "api/v1/") };
        owner.DefaultRequestHeaders.Add("X-Interaction-Client", "1");
        using var guest = new HttpClient { BaseAddress = owner.BaseAddress };
        guest.DefaultRequestHeaders.Add("X-Interaction-Client", "1");
        using var api = new DeviceApi(origin);
        using var timer = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        var ct = timer.Token;
        var handle = "cs_" + Guid.NewGuid().ToString("N")[..16];
        var password = Guid.NewGuid().ToString("N");
        using var signUp = await owner.PostAsJsonAsync("auth/register", new { handle, password, displayName = "Sample" }, ct);
        signUp.EnsureSuccessStatusCode();
        try
        {
            var device = await api.EnrollAsync(handle, password, "Receiver", ["message"], ct);
            await api.UpdateAsync(device, ["message", "quiz"], device.Permissions, ct);
            var conflict = await Assert.ThrowsAsync<ServiceException>(() => api.UpdateAsync(device, [], device.Permissions, ct));
            Assert.Equal(409, conflict.Status);
            using var share = await owner.PostAsJsonAsync("links", new
            {
                label = "Browser", deviceId = device.Id, permissions = new[] { "message" }, expiresIn = 600, singleUse = true,
            }, ct);
            share.EnsureSuccessStatusCode();
            var token = new Uri((await share.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("url").GetString()!).Fragment[1..];
            using var join = await guest.PostAsJsonAsync("guest/access", new { token }, ct);
            join.EnsureSuccessStatusCode();
            guest.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
                (await join.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("token").GetString());
            var gate = new ConsentGate(Catalog.Load(), device.Id, device.Permissions);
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
            foreach (var (action, state) in new[] { ("accept","accepted"), ("start","executing"), ("complete","completed") })
            {
                var response = await api.DecideAsync(device, incoming.Request, action, ct: ct);
                Assert.Equal(state, response.Status);
            }
            await empty.Task.WaitAsync(ct);
            await listen;
            var panel = await guest.GetFromJsonAsync<JsonElement>("guest/session", ct);
            Assert.Equal("completed", panel.GetProperty("requests")[0].GetProperty("status").GetString());
            Assert.Equal("Receiver", gate.ServerLabel);
            Assert.Equal(new[] { "message", "quiz" }, gate.ServerPermissions);
            var stop = await api.SafetyAsync(device, "emergency_stop", ct);
            Assert.True(stop.Paused && stop.LinksSuspended);
            var failed = await Assert.ThrowsAsync<ServiceException>(() => api.SafetyAsync(device, "resume", ct, stop.SafetyRevision - 1));
            Assert.Equal("safety_changed", failed.Code);
            var resume = await api.SafetyAsync(device, "resume", ct, stop.SafetyRevision);
            Assert.False(resume.Paused);
            Assert.True(resume.LinksSuspended);
            await api.RevokeAsync(device, ct);
            using var revoked = await guest.GetAsync("guest/session", ct);
            Assert.Equal(HttpStatusCode.Unauthorized, revoked.StatusCode);
        }
        finally
        {
            using var deletion = new HttpRequestMessage(HttpMethod.Delete, "me") { Content = new StringContent(JsonSerializer.Serialize(new { password }), System.Text.Encoding.UTF8, "application/json") };
            using var deleted = await owner.SendAsync(deletion);
            deleted.EnsureSuccessStatusCode();
        }
    }
}
