using System.Runtime.CompilerServices;
using System.Text.Json;
using YoursRemotely.Core;
using Xunit;

namespace YoursRemotely.Tests;

public sealed class ReceiverTests
{
    private static readonly Catalog Catalog = Catalog.Load();
    private const string Device = "1234567890abcdef1234567890abcdef";
    private const string GrantId = "22222222222222222222222222222222";
    private const string Generation = "33333333333333333333333333333333";
    private const string RequestId = "44444444444444444444444444444444";
    // Advancing through many synthetic frames must not age unrelated fixtures on slower runners.
    private const long Now = 1_800_000_000;
    private static readonly Delivery Request = new(RequestId, "message", JsonSerializer.SerializeToElement(new { text = "Hi" }),
        10, false, GrantId, Generation, "link", "requested", Now, Now + 30, Now + 100);
    private static readonly DeviceSnapshot State = new("device", Device, Generation, Now + 500, false, false,
        ["message"], [new Grant(GrantId, "link", "Label", Now + 200, ["message"])], [Request], 0, "Receiver", Wire.DeviceProtocol, "online");

    private static StateFrame Frame(DeviceSnapshot state, long seq = 1) => new(1, "state", seq, Now, state);

    [Fact]
    public void LabelsMustContainVisibleContentAndNoDirectionOverrides()
    {
        foreach (var value in new[] { "\u200b\u2060", "\u00a0", "A\u061cB", "\tA", "A\u2028B",
            "\uD800", "\U000E0061", "\U000F0000", "\U000E0100", "\U000E0100\u0307" })
            Assert.False(Catalog.SafeText(value, 60));
        Assert.True(Catalog.SafeText("Dzięki 👩‍🚀", 60));
        Assert.True(Catalog.SafeText("👩‍🚀", 3));
        Assert.False(Catalog.SafeText("👩‍🚀", 2));
        Assert.True(Catalog.SafeText("🌲", 1));
    }

    [Fact]
    public void EveryCatalogExampleIsValidAndBounded()
    {
        Assert.Equal(14, Catalog.Interactions.Count);
        foreach (var (kind, module) in Catalog.Interactions)
        foreach (var locale in new[] { "en", "pl" })
        {
            var spec = new InteractionSpec(kind, module.Examples[locale], module.Duration.Default);
            Assert.True(Catalog.Validate(spec), kind);
            Assert.False(Catalog.Validate(spec with { Duration = module.Duration.Max + 1 }));
            Assert.False(Catalog.Validate(spec with { Duration = module.Duration.Min - 1 }));
        }
    }

    [Fact]
    public void RejectRetiredSurprisesAndUnsafePlacementEvenWithAnAuthorizedKind()
    {
        foreach (var request in new[]
        {
            Request with { Randomized = true, Duration = 5, Config = Catalog.Interactions["message"].Examples["pl"] },
            Request with { Kind = "points" },
            Request with { Kind = "random" },
            Request with { Config = JsonSerializer.SerializeToElement(new { text = "Hi", position = "cursor" }) },
            Request with { Config = JsonSerializer.SerializeToElement(new { text = "Hi", position = new[] { 70, 30 } }) },
            Request with { Config = JsonSerializer.SerializeToElement(new { position = "top" }) },
        })
        {
            string[] types = [request.Kind];
            var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, types, new ManualClock());
            var state = State with { Permissions = types, Grants = [State.Grants[0] with { Permissions = types }], Requests = [request] };
            if (request.Kind is "points" or "random")
            {
                Assert.Throws<InvalidDataException>(() => gate.Apply(Frame(state), Now));
                Assert.False(gate.Fresh);
            }
            else gate.Apply(Frame(state), Now);
            Assert.Empty(gate.Active);
        }
    }

    [Fact]
    public void PositionsAndEmojiEffectsAreStrictlyEnumerated()
    {
        bool Accept(string kind, object config, int duration = 5) =>
            Catalog.Validate(new InteractionSpec(kind, JsonSerializer.SerializeToElement(config), duration));
        foreach (var position in Catalog.Interactions["message"].Fields["position"].Options!)
        {
            Assert.True(Accept("reaction", new { symbol = "star", position }));
            Assert.True(Accept("message", new { text = "OK", position }));
            Assert.True(Accept("click", new { target = 3, position }));
            Assert.False(Accept("sound", new { clip = "pop", position }));
        }
        foreach (var motion in new[] { "scatter", "avalanche" })
        {
            Assert.True(Accept("reaction", new { symbol = "heart", motion }));
            Assert.False(Accept("reaction", new { symbol = "heart", motion, position = "top" }));
        }
        Assert.False(Accept("reaction", new { symbol = "clap", motion = "other" }));
        Assert.False(Accept("reaction", new { symbol = "clap", position = (string?)null }));
        Assert.False(Accept("sound", new { clip = "bell" }, 10));
        Assert.False(Accept("sound", new { clip = "https://example.invalid/" }));
        Assert.True(Accept("typing", new { phrase = "A" }, 600));
        Assert.False(Accept("typing", new { phrase = "A" }, 601));
    }

    [Fact]
    public void SocketCannotExtendTheEnrolledDeviceExpiry()
    {
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], new ManualClock());
        gate.Apply(Frame(State), Now);
        Assert.Single(gate.Active);
        var extended = State with { ExpiresAt = State.ExpiresAt + 1 };
        Assert.Throws<InvalidDataException>(() => gate.Apply(Frame(extended, 2), Now));
        Assert.Empty(gate.Active);
        Assert.False(gate.Fresh);
        Assert.Throws<InvalidDataException>(() => gate.Apply(Frame(extended), Now));
        var expired = State with { ExpiresAt = Now };
        Assert.Throws<InvalidDataException>(() => gate.Apply(Frame(expired) with { ServerTime = Now - 1 }, Now));
    }

    [Fact]
    public void RequestsCannotExtendTheirDecisionOrStartWindow()
    {
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], new ManualClock());
        var stale = Request with { CreatedAt = Now - 20, Deadline = Now + 11 };
        gate.Apply(Frame(State with { Requests = [stale] }), Now);
        Assert.Empty(gate.Active);
        var next = Request with { Id = Guid.NewGuid().ToString("N") };
        gate.Apply(Frame(State with { Requests = [next] }, 2), Now);
        Assert.Single(gate.Active);
        var slow = next with { Status = "accepted", Deadline = Now + 7 };
        gate.Apply(Frame(State with { Requests = [slow] }, 3), Now);
        Assert.Empty(gate.Active);
    }

    [Fact]
    public void ReplayedPolicyCannotUndoASafetyChangeEvenAfterReconnect()
    {
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], new ManualClock());
        gate.Apply(Frame(State with { Paused = true, SafetyRevision = 3 }), Now);
        gate.Disconnect();
        Assert.Throws<InvalidDataException>(() => gate.Apply(Frame(State with { SafetyRevision = 2 }), Now));
        Assert.True(gate.Paused);
        Assert.Empty(gate.Active);
        Assert.Equal(3, gate.SafetyRevision);
    }

    [Fact]
    public void RequiresDeviceAndLocalAndScopedConsent()
    {
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, [], new ManualClock());
        gate.Apply(Frame(State), Now);
        Assert.Empty(gate.Active);
        gate.SetPermissions(["message"]);
        gate.Apply(Frame(State, 2), Now);
        Assert.Empty(gate.Active);

        foreach (var denied in new[]
        {
            State with { Paused = true }, State with { LinksSuspended = true },
            State with { Permissions = [] }, State with { Grants = [] },
            State with { Grants = [State.Grants[0] with { Permissions = ["quiz"] }] },
            State with { Grants = [State.Grants[0] with { Permissions = ["message", "unrecognized"] }] },
            State with { Grants = [State.Grants[0] with { AllowFlows = true }] },
            State with { Grants = [State.Grants[0] with { Permissions = ["message", "message"] }] },
            State with { Grants = [State.Grants[0] with { ExpiresAt = Now }] },
            State with { Grants = [State.Grants[0] with { Source = "member" }] },
            State with { Requests = [Request with { Status = "executing" }] },
            State with { Requests = [Request with { Randomized = true }] },
            State with { Requests = [Request with { Duration = 3600 }] },
            State with { Requests = [Request with { Generation = Device }] },
            State with { Requests = [Request with { Deadline = Now }] },
            State with { Requests = [Request with { AuthorizedUntil = Now + 250 }] },
            State with { Requests = [Request with { Config = JsonSerializer.SerializeToElement(new { text = "Hi", url = "x" }) }] },
        })
        {
            gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], new ManualClock());
            gate.Apply(Frame(denied), Now);
            Assert.Empty(gate.Active);
        }
    }

    [Fact]
    public void AutomatedInvitationsRequireAnExplicitMemberFlowGrant()
    {
        var request = Request with { Source = "member", RunId = "55555555555555555555555555555555" };
        var grant = State.Grants[0] with { Source = "member", AllowFlows = true };
        var authorized = State with { Grants = [grant], Requests = [request] };
        foreach (var denied in new[]
        {
            authorized with { Grants = [grant with { AllowFlows = false }] },
            authorized with { Requests = [request with { RunId = "" }] },
            State with { Grants = [State.Grants[0] with { AllowFlows = true }], Requests = [Request with { RunId = request.RunId }] },
        })
        {
            var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], new ManualClock());
            gate.Apply(Frame(denied), Now);
            Assert.Empty(gate.Active);
        }
        var allowed = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], new ManualClock());
        allowed.Apply(Frame(authorized), Now);
        Assert.Single(allowed.Active);
        allowed.Apply(Frame(authorized with { Requests = [request with { RunId = null }] }, 2), Now);
        Assert.Empty(allowed.Active);
    }

    [Fact]
    public void StopAndWithdrawalNeverRestorePendingWork()
    {
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], new ManualClock());
        gate.Apply(Frame(State), Now);
        Assert.Single(gate.Active);
        gate.SetLocal(true, true);
        Assert.Empty(gate.Active);
        gate.SetLocal(false, false);
        gate.Apply(Frame(State, 2), Now);
        Assert.Empty(gate.Active);
        gate.Disconnect();
        gate.Apply(Frame(State), Now);
        Assert.Empty(gate.Active);
    }

    [Fact]
    public void ChangedContentsOrStaleFramesFailClosed()
    {
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], new ManualClock());
        gate.Apply(Frame(State), Now);
        var changed = Request with { Config = JsonSerializer.SerializeToElement(new { text = "Different" }) };
        gate.Apply(Frame(State with { Requests = [changed] }, 2), Now);
        Assert.Empty(gate.Active);
        foreach (var invalid in new[]
        {
            Frame(State with { Requests = [Request with { Id = "../foreign" }] }),
            Frame(State with { Grants = [State.Grants[0], State.Grants[0]] }),
            Frame(State with { Grants = [State.Grants[0] with { Id = "" }] }),
            Frame(State with { DeviceId = GrantId }), Frame(State with { Requests = [Request, Request] }),
            Frame(State, 2), Frame(State) with { V = 2 },
        })
        {
            var fresh = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], new ManualClock());
            Assert.Throws<InvalidDataException>(() => fresh.Apply(invalid, Now));
            Assert.Empty(fresh.Active);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StopOrDismissBeforeDelayedAutomaticClaimCannotStart(bool emergency)
    {
        var transport = new DelayedTransport();
        var enrollment = new Enrollment(Device, "Mine", "test", Now + 500, ["message"]);
        await using var receiver = new Receiver(transport, enrollment, Catalog, new LocalSafety(), new ManualClock());
        receiver.Start();
        Assert.Single(receiver.Gate.Active);
        Assert.Contains("claim", transport.Actions);
        if (emergency) receiver.EmergencyStop();
        else receiver.Dismiss(Request);
        Assert.Empty(receiver.Gate.Active);
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        receiver.Changed += () => changed.TrySetResult();
        transport.Accepted.SetResult(new Decision(RequestId, "accepted", Now + 6));
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Empty(receiver.Running);
        Assert.DoesNotContain("start", transport.Actions);
        if (emergency) Assert.True(receiver.Safety.PendingStop);
    }

    [Theory]
    [InlineData("http://server.invalid")]
    [InlineData("http://loopback")]
    [InlineData("http://127.1")]
    [InlineData("http://localhost.")]
    [InlineData("http://127.0.0.1:0")]
    [InlineData("https://example.org:65536")]
    [InlineData("https://example.org/guest/..")]
    [InlineData("https://example.org#")]
    [InlineData("https://example.org\n")]
    [InlineData("http://localhost/../")]
    [InlineData("https://foo:bar@server.invalid/")]
    [InlineData("https://example.org/?key=x")]
    [InlineData("file:///C:/")]
    public void DisallowUntrustedServerUris(string uri) => Assert.Throws<ArgumentException>(() => DeviceApi.Origin(uri));

    [Fact]
    public void CompiledServiceUsesHttpsAndWebLinksStayOnTheSameOrigin()
    {
        Assert.Equal(Uri.UriSchemeHttps, ServiceOrigin.Production.Scheme);
        Assert.Equal("https://yoursremotely.app/", ServiceOrigin.Production.AbsoluteUri);
        Assert.False(ServiceOrigin.Production.IsLoopback);
#if DEBUG || YOURS_REMOTELY_REVIEW
        Assert.True(ServiceOrigin.Current.IsLoopback);
        Assert.NotEqual(ServiceOrigin.Production, ServiceOrigin.Current);
#else
        Assert.Equal(ServiceOrigin.Production, ServiceOrigin.Current);
#endif
        Assert.Throws<ArgumentException>(() => ServiceOrigin.Loopback(ServiceOrigin.Production.AbsoluteUri));
        Assert.Equal(ServiceOrigin.Authority + "/safety", ServiceOrigin.Web("/safety").AbsoluteUri);
        foreach (var url in new[] { "//other.invalid", @"\/other.invalid", "https://other.invalid", "file:///etc" })
            Assert.Throws<ArgumentException>(() => ServiceOrigin.Web(url));
    }

    [Theory]
    [InlineData("http://127.0.0.1:5173")]
    [InlineData("http://localhost:5173/")]
    [InlineData("https://receiver.example.invalid")]
    [InlineData("https://receiver.example.invalid:8443/")]
    public void TrustedServerOriginsRetainTheirAuthority(string value) =>
        Assert.Equal(value.TrimEnd('/'), DeviceApi.Origin(value).GetLeftPart(UriPartial.Authority));

    [Theory]
    [InlineData(-5)]
    [InlineData(5)]
    public void UnmeasuredClockKeepsTheOriginalFiveSecondBoundary(int offset)
    {
        var clock = new ManualClock();
        clock.Adjust(0, offset);
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], clock);
        gate.Apply(Frame(State), Now + offset);
        Assert.True(gate.IsCurrent(RequestId, Generation));
    }

    [Theory]
    [InlineData(-90)]
    [InlineData(-6)]
    [InlineData(6)]
    [InlineData(90)]
    public async Task UnmeasuredSkewHasAnActionableStatusAndCannotStartWork(int offset)
    {
        var clock = new ManualClock();
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], clock);
        Assert.Throws<ClockSkewException>(() => gate.Apply(Frame(State) with { ServerTime = Now + offset }, Now));
        Assert.Empty(gate.Active);
        Assert.False(gate.Fresh);
        clock.Adjust(0, -offset);
        var transport = new DelayedTransport();
        await using var receiver = new Receiver(transport, new Enrollment(Device, "Mine", "test", State.ExpiresAt,
            ["message"]), Catalog, new LocalSafety(), clock);
        receiver.Start();
        Assert.Equal(ConnectionStatus.ClockSkew, receiver.Status);
        Assert.Empty(transport.Actions);
        Assert.False(receiver.CanResume);
    }

    private static ServiceClock Measure(ManualClock clock, long serverSeconds = Now)
    {
        var probe = new ServiceClock.Probe(clock);
        var sample = JsonSerializer.SerializeToElement(new { serverTimeMs = serverSeconds * 1000 });
        return Assert.IsType<ServiceClock>(probe.Complete(sample));
    }

    [Theory]
    [InlineData(-240)]
    [InlineData(-6)]
    [InlineData(6)]
    [InlineData(240)]
    public void FreshTicketBoundsStableSkewWithoutMovingDeadlinesOrLearningFromFrames(int offset)
    {
        var clock = new ManualClock();
        clock.Adjust(0, offset);
        var sample = Measure(clock);
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], clock);
        var expires = State with { Requests = [Request with { Deadline = Now + 3 }] };
        var first = Frame(expires) with { Timing = sample };
        gate.Apply(first, Now + offset);
        Assert.True(gate.IsCurrent(RequestId, Generation));
        clock.Adjust(2, 2);
        gate.Apply(first with { Seq = 2, ServerTime = Now + 1 }, Now + offset + 2);
        Assert.Equal(Now + 2, gate.CurrentTime);
        clock.Adjust(1, 1);
        Assert.False(gate.IsCurrent(RequestId, Generation));
        Assert.Throws<InvalidDataException>(() => gate.Apply(first with
            { Seq = 3, ServerTime = Now + 3, Timing = Measure(clock, Now + 3) }, Now + offset + 3));
        Assert.Empty(gate.Active);
        Assert.False(gate.Fresh);
        // Even a new connection to the same device cannot revive a previous ID.
        gate.Apply(Frame(State) with { ServerTime = Now + 3, Timing = Measure(clock, Now + 3) }, Now + offset + 3);
        Assert.Empty(gate.Active);
    }

    [Theory]
    [InlineData(0, 60)]
    [InlineData(3, -3)]
    [InlineData(5, 5)]
    public void MeasuredSkewCannotBridgeSuspendClockRollbackOrMissedHeartbeat(int elapsed, int wall)
    {
        var clock = new ManualClock();
        clock.Adjust(0, -60);
        var sample = Measure(clock);
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], clock);
        var first = Frame(State) with { Timing = sample };
        gate.Apply(first, Now - 60);
        Assert.Single(gate.Active);
        clock.Adjust(elapsed, wall);
        Assert.False(gate.IsCurrent(RequestId, Generation));
        Assert.False(gate.Fresh);
        var next = first with { Seq = 2, ServerTime = Now + elapsed };
        if (elapsed == wall)
            Assert.Throws<InvalidDataException>(() => gate.Apply(next, Now - 60 + wall));
        else
            Assert.Throws<ClockSkewException>(() => gate.Apply(next, Now - 60 + wall));
        Assert.Empty(gate.Active);
    }

    [Fact]
    public void ClockEvidenceIsBoundedAndNeverGivesBackElapsedTime()
    {
        var clock = new ManualClock();
        var start = new ServiceClock.Probe(clock);
        JsonElement Stamp(long offset) => JsonSerializer.SerializeToElement(new { serverTimeMs = (Now + offset) * 1000 });
        Assert.Null(start.Complete(JsonSerializer.SerializeToElement(new { })));
        Assert.Throws<InvalidDataException>(() => start.Complete(JsonSerializer.SerializeToElement(new { serverTimeMs = "invalid" })));
        Assert.Throws<InvalidDataException>(() => start.Complete(JsonSerializer.SerializeToElement(new { serverTimeMs = long.MaxValue })));
        Assert.Throws<ClockSkewException>(() => start.Complete(Stamp(-301)));
        Assert.Throws<ClockSkewException>(() => start.Complete(Stamp(301)));
        clock.Adjust(1, 1);
        var bound = Assert.IsType<ServiceClock>(start.Complete(Stamp(0)));
        Assert.Equal(Now + 1, bound.Now);
        clock.Adjust(0, 1);
        Assert.Equal(Now + 2, bound.Now);
        clock.Adjust(0, -1);
        Assert.Equal(Now + 2, bound.Now);
        clock.Adjust(1, 1);
        Assert.Equal(Now + 3, bound.Now);
        Assert.Null(start.Complete(Stamp(1)));
        Assert.Throws<ClockSkewException>(() => start.Complete(Stamp(30)));
        clock.Adjust(0, 10);
        Assert.Throws<ClockSkewException>(() => start.Complete(Stamp(2)));
        Assert.Equal(long.MaxValue, bound.Now);
        clock.Adjust(0, -10);
        Assert.Equal(long.MaxValue, bound.Now);
    }

    [Fact]
    public void StaleOrFutureFirstFrameCannotSetOrOverrideTheTicketClock()
    {
        var clock = new ManualClock();
        clock.Adjust(0, 30);
        var sample = Measure(clock);
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], clock);
        var frame = Frame(State) with { Timing = sample };
        Assert.Throws<InvalidDataException>(() => gate.Apply(frame with { ServerTime = Now - 1 }, Now + 30));
        Assert.Throws<ClockSkewException>(() => gate.Apply(frame with { ServerTime = Now + 30 }, Now + 30));
        clock.Adjust(6, 6);
        Assert.Throws<ClockSkewException>(() => gate.Apply(frame, Now + 36));
        Assert.Empty(gate.Active);
        Assert.Null(JsonSerializer.Deserialize<StateFrame>(JsonSerializer.Serialize(frame, Wire.Json), Wire.Json)!.Timing);
    }

    [Fact]
    public void ClockRollbackDoesNotRestoreConsentAndStaleHeartbeatsRequireReconnection()
    {
        var clock = new ManualClock();
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], clock);
        var expires = State with { Requests = [Request with { Deadline = Now + 3 }] };
        gate.Apply(Frame(expires), Now);
        clock.Adjust(2, -2);
        Assert.True(gate.IsCurrent(RequestId, Generation));
        gate.Apply(Frame(expires, 2) with { ServerTime = Now + 1 }, Now - 2);
        clock.Adjust(1, 0);
        Assert.False(gate.IsCurrent(RequestId, Generation));
        Assert.Equal(Now + 3, gate.CurrentTime);
        clock.Adjust(4, 4);
        Assert.False(gate.Fresh);
        Assert.Throws<InvalidDataException>(() => gate.Apply(Frame(expires, 3) with { ServerTime = Now + 7 }, Now + 2));
        Assert.Empty(gate.Active);
        Assert.Null(gate.Generation);
    }

    [Fact]
    public void SuspendWithoutAMonotonicClockTickStillExpiresTheLease()
    {
        var clock = new ManualClock();
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], clock);
        gate.Apply(Frame(State), Now);
        clock.Adjust(0, 60);
        Assert.False(gate.IsCurrent(RequestId, Generation));
        Assert.False(gate.Fresh);
        clock.Adjust(0, -60);
        Assert.False(gate.Fresh);
        Assert.Throws<InvalidDataException>(() => gate.Apply(Frame(State, 2), Now));
        Assert.Empty(gate.Active);
    }

    [Fact]
    public void FrequentFramesCannotDiscardFractionalElapsedTimeAfterRollback()
    {
        var clock = new ManualClock();
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], clock);
        var expires = State with { Requests = [Request with { Deadline = Now + 2 }] };
        gate.Apply(Frame(expires), Now);
        clock.Adjust(0, -1);
        for (var seq = 2; seq <= 6; seq++)
        {
            clock.TickMilliseconds(400);
            gate.Apply(Frame(expires, seq), Now - 1);
        }
        Assert.True(gate.Fresh);
        Assert.Equal(Now + 2, gate.CurrentTime);
        Assert.Empty(gate.Active);
    }

    [Fact]
    public void ReversingAnObservedWallCorrectionCannotReopenAnExpiredRequest()
    {
        var clock = new ManualClock();
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], clock);
        gate.Apply(Frame(State with { Requests = [Request with { Deadline = Now + 2 }] }), Now);
        clock.Adjust(0, 2);
        Assert.False(gate.IsCurrent(RequestId, Generation));
        clock.Adjust(0, -2);
        Assert.False(gate.IsCurrent(RequestId, Generation));
        Assert.Equal(Now + 2, gate.CurrentTime);
    }

    [Fact]
    public void RepeatedOldServiceTimestampsCannotRefreshAConnectionWithAFrozenClock()
    {
        var clock = new ManualClock();
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], clock);
        gate.Apply(Frame(State), Now);
        for (var seq = 2; seq <= 6; seq++)
        {
            clock.Adjust(1, 0);
            gate.Apply(Frame(State, seq), Now);
        }
        clock.Adjust(1, 0);
        Assert.Throws<ClockSkewException>(() => gate.Apply(Frame(State, 7), Now));
        Assert.Empty(gate.Active);
        Assert.False(gate.Fresh);
    }

    [Fact]
    public void RegressingDeliveryStatesAndExtendedDeadlinesAreDiscarded()
    {
        foreach (var update in new[]
        {
            Request with { Status = "requested" },
            Request with { Status = "accepted", Deadline = Now + 5 },
            Request with { Status = "executing", Deadline = Now + 12 }
        })
        {
            var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], new ManualClock());
            gate.Apply(Frame(State), Now);
            var active = Request with { Status = "executing", Deadline = Now + 10 };
            gate.Apply(Frame(State with { Requests = [active] }, 2), Now);
            Assert.Single(gate.Active);
            gate.Apply(Frame(State with { Requests = [update] }, 3), Now);
            Assert.Empty(gate.Active);
        }
    }

    [Theory]
    [InlineData(true, false, 1)]
    [InlineData(false, true, 1)]
    [InlineData(true, true, 0)]
    public async Task PartialOrOldEmergencyConfirmationKeepsTheLocalVeto(bool paused, bool suspended, long revision)
    {
        var transport = new DelayedTransport { Reply = new SafetyState(paused, suspended, revision) };
        var enrollment = new Enrollment(Device, "Mine", "test", Now + 500, ["message"]);
        await using var receiver = new Receiver(transport, enrollment, Catalog, new LocalSafety(true, true, PendingStop: true), new ManualClock());
        receiver.Start();
        Assert.True(receiver.Safety.Pending);
        Assert.True(receiver.Gate.Paused);
        Assert.True(receiver.Gate.LinksOff);
        Assert.Empty(receiver.Gate.Active);
        Assert.Equal(ConnectionStatus.InvalidState, receiver.Status);
        await Assert.ThrowsAsync<ServiceException>(() => receiver.ResumeAsync(false));
    }

    [Fact]
    public async Task LinkEnableWaitsForTheDisplayedWithdrawalAndNeverReusesAnEarlierGesture()
    {
        var transport = new DelayedTransport { Reply = new SafetyState(false, true, 1) };
        var enrollment = new Enrollment(Device, "Mine", "test", Now + 500, ["message"]);
        await using var receiver = new Receiver(transport, enrollment, Catalog, new LocalSafety(), new ManualClock());
        receiver.Start();
        receiver.SuspendLinks();
        Assert.False(receiver.Safety.Pending);
        Assert.True(receiver.Gate.LinksOff);
        Assert.False(receiver.CanResume);
        Assert.Equal("safety_pending", (await Assert.ThrowsAsync<ServiceException>(() => receiver.ResumeAsync(true))).Code);
        Assert.Single(transport.SafetyActions);

        var withdrawn = State with { LinksSuspended = true, SafetyRevision = 1, Grants = [], Requests = [] };
        receiver.Gate.Apply(Frame(withdrawn, 2), Now);
        Assert.True(receiver.CanResume);
        Assert.Equal("safety_changed", (await Assert.ThrowsAsync<ServiceException>(() => receiver.ResumeAsync(true, 0))).Code);
        Assert.Single(transport.SafetyActions);
        transport.Reply = new SafetyState(false, false, 2);
        await receiver.ResumeAsync(true, 1);
        Assert.Equal(("enable_links", (long?)1), transport.SafetyActions.Last());
        Assert.False(receiver.CanResume);
        Assert.True(receiver.Gate.LinksOff);
        receiver.Gate.Apply(Frame(State with { SafetyRevision = 2, Requests = [] }, 3), Now);
        Assert.True(receiver.CanResume);
        Assert.False(receiver.Gate.LinksOff);
        Assert.Empty(receiver.Gate.Active);
    }

    [Fact]
    public async Task ASecondGestureOrALateResponseCannotRelaxANewerPause()
    {
        var waiting = new TaskCompletionSource<SafetyState>(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new DelayedTransport { PendingSafety = waiting.Task };
        var enrollment = new Enrollment(Device, "Mine", "test", Now + 500, ["message"]);
        await using var receiver = new Receiver(transport, enrollment, Catalog, new LocalSafety(true, true), new ManualClock());
        receiver.Start();
        var resume = receiver.ResumeAsync(false, 0);
        Assert.False(receiver.CanResume);
        await Assert.ThrowsAsync<ServiceException>(() => receiver.ResumeAsync(true, 0));
        Assert.Single(transport.SafetyActions);
        receiver.Gate.Apply(Frame(State with { Paused = true, LinksSuspended = true, SafetyRevision = 2, Requests = [] }, 2), Now);
        waiting.SetResult(new SafetyState(false, true, 1));
        await resume.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.True(receiver.Safety.Paused);
        Assert.True(receiver.Safety.LinksOff);
        Assert.Empty(receiver.Gate.Active);
    }

    [Fact]
    public async Task ResumeNeedsAConfirmedNewerSafetyVersion()
    {
        var transport = new DelayedTransport { Reply = new SafetyState(false, false, 0) };
        var enrollment = new Enrollment(Device, "Mine", "test", Now + 500, ["message"]);
        await using var receiver = new Receiver(transport, enrollment, Catalog, new LocalSafety(true, true), new ManualClock());
        receiver.Start();
        await Assert.ThrowsAsync<InvalidDataException>(() => receiver.ResumeAsync(false));
        Assert.True(receiver.Gate.Paused);
        transport.Reply = new SafetyState(false, false, 1);
        await receiver.ResumeAsync(false);
        Assert.False(receiver.Gate.Paused);
        Assert.True(receiver.Gate.LinksOff);
        Assert.Empty(receiver.Gate.Active);
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("stop")]
    [InlineData("disconnect")]
    [InlineData("failure")]
    public async Task PermissionRemovalTakesEffectBeforeTheServerAnswers(string outcome)
    {
        var transport = new DelayedTransport();
        var enrollment = new Enrollment(Device, "Mine", "test", State.ExpiresAt, ["message"]);
        await using var receiver = new Receiver(transport, enrollment, Catalog, new LocalSafety(), new ManualClock());
        var saved = new List<string[]>();
        receiver.PermissionsChanged += saved.Add;
        receiver.Start();
        Assert.Single(receiver.Gate.Active);
        var confirmation = receiver.UpdatePermissionsAsync(["quiz"]);
        Assert.True(receiver.SavingPermissions);
        Assert.Empty(receiver.Gate.Active);
        Assert.Empty(receiver.Gate.Allowed);
        Assert.Empty(Assert.Single(saved));
        var busy = await Assert.ThrowsAsync<ServiceException>(() => receiver.UpdatePermissionsAsync(["message"]));
        Assert.Equal("device_busy", busy.Code);
        Assert.Single(transport.Actions, a => a == "permissions");
        if (outcome == "stop") receiver.EmergencyStop();
        if (outcome == "disconnect") receiver.Gate.Disconnect();
        if (outcome == "failure") transport.Saved.SetException(new HttpRequestException());
        else transport.Saved.SetResult();

        if (outcome == "confirm")
        {
            await confirmation;
            Assert.Equal("quiz", Assert.Single(receiver.Gate.Allowed));
            Assert.Equal("quiz", Assert.Single(saved.Last()));
        }
        else
        {
            if (outcome == "failure") await Assert.ThrowsAsync<HttpRequestException>(() => confirmation);
            else await Assert.ThrowsAsync<ServiceException>(() => confirmation);
            Assert.Empty(receiver.Gate.Allowed);
            Assert.Single(saved);
        }
        Assert.False(receiver.SavingPermissions);
    }

    [Fact]
    public void PendingWithdrawalStaysBoundToTheEnrolledDevice()
    {
        var old = new LocalSafety(true, true, true, true, true);
        Assert.Equal(new LocalSafety(true, true), old.ForNewEnrollment());
        var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], new ManualClock());
        gate.Apply(Frame(State with { Paused = true, SafetyRevision = 4 }), Now);
        gate.Disconnect();
        Assert.Throws<InvalidDataException>(() => gate.Apply(Frame(State with { SafetyRevision = 4 }), Now));
        Assert.True(gate.Paused);
    }

    [Fact]
    public void RejectsDuplicateWireProperties()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<SafetyState>(
            """{"paused":true,"paused":false,"linksSuspended":true,"safetyRevision":2}""", Wire.Json));
    }

    [Fact]
    public async Task DelayedAutomaticClaimAfterHeartbeatLossCannotStartAnInteraction()
    {
        var clock = new ManualClock();
        var transport = new DelayedTransport();
        var enrollment = new Enrollment(Device, "Mine", "test", Now + 500, ["message"]);
        await using var receiver = new Receiver(transport, enrollment, Catalog, new LocalSafety(), clock);
        receiver.Start();
        Assert.Contains("claim", transport.Actions);
        clock.Adjust(5, 5);
        var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        receiver.Changed += () => changed.TrySetResult();
        transport.Accepted.SetResult(new Decision(RequestId, "accepted", Now + 6));
        await changed.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Empty(receiver.Running);
        Assert.DoesNotContain("start", transport.Actions);
        await Assert.ThrowsAsync<ServiceException>(() => receiver.ResumeAsync(false));
    }

    [Fact]
    public async Task ReplayCapacityStopsNewStreamsButStillConfirmsEmergencyStop()
    {
        var clock = new ManualClock();
        var transport = new DelayedTransport { FillReplaySet = true, Reply = new SafetyState(true, true, 1) };
        var enrollment = new Enrollment(Device, "Mine", "test", Now + 500, ["message"]);
        await using var receiver = new Receiver(transport, enrollment, Catalog, new LocalSafety(), clock);
        var confirmed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        receiver.SafetyChanged += safety =>
        {
            if (!safety.Pending && safety.Paused && safety.LinksOff) confirmed.TrySetResult();
        };
        receiver.Start();
        Assert.Equal(65_537, transport.Offered);
        Assert.Equal(ConnectionStatus.RestartRequired, receiver.Status);
        Assert.Empty(receiver.Gate.Active);
        Assert.False(receiver.Gate.Fresh);
        receiver.EmergencyStop();
        Assert.True(receiver.Gate.Paused && receiver.Gate.LinksOff);
        await confirmed.Task.WaitAsync(TimeSpan.FromSeconds(3));
        Assert.Equal(ConnectionStatus.RestartRequired, receiver.Status);
        Assert.Throws<InvalidDataException>(() => receiver.Gate.Apply(Frame(State with { Requests = [] }), Now));
        Assert.Equal(1, transport.Opened);
        Assert.Empty(receiver.Gate.Active);
    }

    private sealed class ManualClock : TimeProvider
    {
        private long _ticks;
        private long _utc = Now;
        public override long TimestampFrequency => 1000;
        public override long GetTimestamp() => _ticks;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.FromUnixTimeSeconds(_utc);
        public void Adjust(long elapsed, long wall) { _ticks += elapsed * TimestampFrequency; _utc += wall; }
        public void TickMilliseconds(int elapsed) => _ticks += elapsed;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task StartsOnceWithoutInputOnlyAfterReceiptAndExecutingSnapshot(bool stop)
    {
        var frames = new TaskCompletionSource<DeviceSnapshot>(TaskCreationOptions.RunContinuationsAsynchronously);
        var transport = new DelayedTransport { Next = frames };
        transport.Accepted.SetResult(new Decision(RequestId, "accepted", Now + 6));
        var enrollment = new Enrollment(Device, "Mine", "test", Now + 500, ["message"]);
        await using var receiver = new Receiver(transport, enrollment, Catalog, new LocalSafety(), new ManualClock());
        var visible = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        receiver.Changed += () => { if (receiver.Running.Any()) visible.TrySetResult(); };
        receiver.Start();
        Assert.Equal(["claim", "start"], transport.Actions);
        Assert.Empty(receiver.Running);
        var live = Request with { Status = "executing", Deadline = Now + 13 };
        frames.SetResult(State with { Requests = [live] });
        await visible.Task.WaitAsync(TimeSpan.FromSeconds(2));
        Assert.Equal(RequestId, Assert.Single(receiver.Running).Request.Id);
        if (stop) receiver.EmergencyStop();
        else receiver.Gate.Apply(Frame(State with { Grants = [], Requests = [] }, 3), Now);
        Assert.Empty(receiver.Running);
        Assert.False(await receiver.CompleteAsync(live, new { }));
        Assert.Equal(["claim", "start"], transport.Actions);
    }

    [Fact]
    public async Task NoAutomaticDeliveryForUnknownProtocolMissingConsentOrMalformedReceipt()
    {
        foreach (var protocol in new[] { 1, 3 })
        {
            var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], new ManualClock());
            Assert.Throws<InvalidDataException>(() => gate.Apply(Frame(State with { Protocol = protocol }), Now));
        }
        foreach (var state in new[] { State with { Grants = [] }, State with { Paused = true },
            State with { Requests = [Request with { Kind = "unsupported" }] }, State })
        {
            var transport = new DelayedTransport { First = state };
            transport.Accepted.SetResult(new Decision(RequestId, "accepted", Now + 99));
            await using var receiver = new Receiver(transport, new Enrollment(Device, "Mine", "test", Now + 500,
                ["message"]), Catalog, new LocalSafety(), new ManualClock());
            receiver.Start();
            Assert.Equal(state == State, transport.Actions.Contains("claim"));
            Assert.DoesNotContain("start", transport.Actions);
            Assert.Empty(receiver.Running);
            Assert.Empty(receiver.Gate.Active);
        }
    }

    [Theory]
    [InlineData("away", true)]
    [InlineData("online", true)]
    [InlineData("offline", false)]
    [InlineData("dnd", false)]
    public void EitherSideCanIndependentlyBlockDeliveryByAvailability(string availability, bool expected)
    {
        foreach (var local in new[] { false, true })
        {
            var gate = new ConsentGate(Catalog, Device, State.ExpiresAt, ["message"], new ManualClock());
            gate.SetLocal(false, false, local ? availability : "online");
            gate.Apply(Frame(State with { Availability = local ? "online" : availability }), Now);
            Assert.Equal(expected, gate.IsCurrent(RequestId, Generation));
            gate.SetLocal(false, false, "dnd");
            Assert.Empty(gate.Active);
            gate.SetLocal(false, false);
            gate.Apply(Frame(State with { SafetyRevision = 1 }, 2), Now);
            Assert.Empty(gate.Active);
        }
    }

    [Fact]
    public async Task OfflineSelectionAndStopRemainLocalVetoesAfterRestart()
    {
        var device = new Enrollment(Device, "Mine", "test", Now + 500, ["message"]);
        var local = new LocalSafety();
        await using (var receiver = new Receiver(new DelayedTransport(), device, Catalog, local, new ManualClock()))
        {
            await receiver.SetAvailabilityAsync("offline", 0);
            receiver.EmergencyStop();
            local = JsonSerializer.Deserialize<LocalSafety>(JsonSerializer.Serialize(receiver.Safety, Wire.Json), Wire.Json)!;
        }
        var service = new DelayedTransport { Reply = new SafetyState(true, true, 1) };
        await using var restored = new Receiver(service, device, Catalog, local, new ManualClock());
        restored.Start();
        Assert.True(restored.Safety.Paused && restored.Safety.LinksOff);
        Assert.Equal("offline", restored.Safety.Availability);
        Assert.Empty(restored.Running);
        Assert.DoesNotContain("claim", service.Actions);
        Assert.Equal("emergency_stop", Assert.Single(service.SafetyActions).Action);
    }

    private sealed class DelayedTransport : IDeviceTransport
    {
        public Task<AvailabilityState> AvailabilityAsync(Enrollment device, string availability, long? revision, CancellationToken ct) =>
            Task.FromResult(new AvailabilityState(availability, (revision ?? 0) + 1));
        public readonly TaskCompletionSource<Decision> Accepted = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly List<string> Actions = [];
        public readonly TaskCompletionSource Saved = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public Task UpdateAsync(Enrollment device, string[] permissions, string[] previousPermissions, CancellationToken ct = default)
        {
            Actions.Add("permissions");
            return Saved.Task;
        }
        public SafetyState? Reply { get; set; }
        public Task<SafetyState>? PendingSafety { get; init; }
        public readonly List<(string Action, long? Revision)> SafetyActions = [];
        public bool FillReplaySet { get; init; }
        public DeviceSnapshot First { get; init; } = State;
        public TaskCompletionSource<DeviceSnapshot>? Next { get; init; }
        public int Opened { get; private set; }
        public int Offered { get; private set; }

        public async IAsyncEnumerable<StateFrame> ReceiveAsync(Enrollment device, [EnumeratorCancellation] CancellationToken ct)
        {
            Opened++;
            if (FillReplaySet && Opened == 1)
            {
                for (var seq = 1; seq <= 65_537; seq++)
                {
                    Offered++;
                    yield return Frame(State with { Requests = [Request with { Id = seq.ToString("x32") }] }, seq);
                }
            }
            else
            {
                yield return Frame(First);
                if (Next is not null)
                {
                    var second = await Next.Task.WaitAsync(ct);
                    yield return Frame(second, 2);
                }
            }
            await Task.Delay(Timeout.Infinite, ct);
        }

        public Task<SafetyState> SafetyAsync(Enrollment device, string action, CancellationToken ct = default, long? safetyRevision = null)
        {
            SafetyActions.Add((action, safetyRevision));
            return PendingSafety ?? (Reply == null ? Task.FromException<SafetyState>(new HttpRequestException("offline")) : Task.FromResult(Reply));
        }

        public Task<Decision> DecideAsync(Enrollment device, Delivery request, string action, object? result = null,
            CancellationToken ct = default)
        {
            Actions.Add(action);
            return action switch
            {
                "claim" => Accepted.Task,
                "start" => Task.FromResult(new Decision(request.Id, "executing", Now + 13)),
                "complete" => Task.FromResult(new Decision(request.Id, "completed", Now + 13)),
                _ => Task.FromResult(new Decision(request.Id, "cancelled", Now)),
            };
        }
    }
}
