using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.FileProviders;
using System.Collections.Concurrent;
using System.Security.Claims;
using System.Text.Json;
using System.Threading.Channels;
using System.Threading.RateLimiting;

// SeisTimer online edition: runs on a Linux server behind Nginx (HTTPS), with user accounts in SQLite.
// SEISTIMER_DATA: folder for the database, profiles and operation state. SEISTIMER_URL: listen address.
var dataDir = Path.GetFullPath(Environment.GetEnvironmentVariable("SEISTIMER_DATA") is { Length: > 0 } configuredData
    ? configuredData : Path.Combine(AppContext.BaseDirectory, "SeisTimerData"));
Directory.CreateDirectory(dataDir);
var users = new UserStore(Path.Combine(dataDir, "seistimer.db"));
if (args.Length > 0 && args[0] == "user") return UserCli.Run(args[1..], users);

var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = AppContext.BaseDirectory });
var listenUrl = Environment.GetEnvironmentVariable("SEISTIMER_URL") is { Length: > 0 } configuredUrl ? configuredUrl : "http://127.0.0.1:3002";
builder.WebHost.UseUrls(listenUrl);
builder.Logging.AddFilter("Microsoft.AspNetCore", LogLevel.Warning);
// Keys survive restarts so users stay signed in after a redeploy.
builder.Services.AddDataProtection().SetApplicationName("SeisTimer")
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDir, "keys")));
// Nginx on the same machine forwards the visitor's address and the https scheme.
builder.Services.Configure<ForwardedHeadersOptions>(o => o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto);
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(o => {
    o.Cookie.Name = "SeisTimer.Auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
    o.ExpireTimeSpan = TimeSpan.FromDays(14);
    o.SlidingExpiration = true;
    o.Events.OnValidatePrincipal = async ctx => {
        // A password, role or account change gives the user a new stamp, which signs out older sessions.
        var current = long.TryParse(ctx.Principal?.FindFirstValue("uid"), out var id) ? users.Find(id) : null;
        if (current is null || current.Disabled || current.Stamp != ctx.Principal!.FindFirstValue("stamp")) {
            ctx.RejectPrincipal();
            await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        }
    };
    o.Events.OnRedirectToLogin = ctx => { ctx.Response.StatusCode = 401; return Task.CompletedTask; };
    o.Events.OnRedirectToAccessDenied = ctx => { ctx.Response.StatusCode = 403; return Task.CompletedTask; };
});
builder.Services.AddRateLimiter(o => {
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(5), QueueLimit = 0 }));
});

var app = builder.Build();
app.UseForwardedHeaders();
app.UseAuthentication();
app.UseRateLimiter();
if (users.Count() == 0)
    Console.WriteLine("No user accounts yet. Create the first admin on the server with: SeisTimer user add <username> admin");

string[] operators = ["admin", "main"];
string? RoleOf(HttpContext ctx) => ctx.User.Identity?.IsAuthenticated == true ? ctx.User.FindFirstValue(ClaimTypes.Role) : null;
string UserOf(HttpContext ctx) => ctx.User.Identity?.Name ?? "?";
long UserIdOf(HttpContext ctx) => long.Parse(ctx.User.FindFirstValue("uid")!);
string HomeFor(string role) => role switch { "ecr" => "/ecr.html", "gunners" => "/gunners.html", _ => "/" };

// Every page and API needs a signed-in user; roles decide which pages and actions are allowed.
app.Use(async (ctx, next) => {
    var p = (ctx.Request.Path.Value ?? "/").ToLowerInvariant();
    var headers = ctx.Response.Headers;
    headers["Referrer-Policy"] = "no-referrer";
    headers["X-Content-Type-Options"] = "nosniff";
    headers["X-Frame-Options"] = "DENY";
    bool open = p is "/login" or "/login.js" or "/style.css" or "/favicon.ico" or "/health" or "/api/login" || p.StartsWith("/images/");
    if (open) { await next(ctx); return; }
    headers.CacheControl = "no-store";
    var role = RoleOf(ctx);
    bool api = p.StartsWith("/api/");
    if (role is null) {
        if (api) ctx.Response.StatusCode = 401;
        else ctx.Response.Redirect("/login?returnUrl=" + Uri.EscapeDataString(ctx.Request.Path + ctx.Request.QueryString));
        return;
    }
    string[]? allowedRoles = p switch {
        "/" or "/index.html" => operators,
        "/ecr.html" => ["admin", "main", "ecr"],
        "/gunners.html" => ["admin", "main", "gunners"],
        "/users.html" or "/users.js" or "/api/audit" => ["admin"],
        _ when p.StartsWith("/api/users") => ["admin"],
        "/app.js" or "/settings.js" or "/api/time" or "/api/state" or "/api/stream" or "/api/me" or "/api/me/password" or "/api/logout" => null,
        _ => operators
    };
    if (allowedRoles is not null && !allowedRoles.Contains(role)) {
        if (!api && p is "/" or "/index.html") { ctx.Response.Redirect(HomeFor(role)); return; }
        ctx.Response.StatusCode = 403;
        if (!api) { ctx.Response.ContentType = "text/plain; charset=utf-8"; await ctx.Response.WriteAsync("Your account does not have access to this page."); }
        return;
    }
    await next(ctx);
});

var embeddedWeb = new ManifestEmbeddedFileProvider(typeof(Operation).Assembly, "wwwroot");
app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = embeddedWeb });
app.UseStaticFiles(new StaticFileOptions { FileProvider = embeddedWeb });
app.MapGet("/login", () => Results.Stream(embeddedWeb.GetFileInfo("login.html").CreateReadStream(), "text/html; charset=utf-8"));

// ---- Sign-in and own account ----
app.MapPost("/api/login", async (HttpContext ctx, LoginRequest req) => {
    var ip = ctx.Connection.RemoteIpAddress?.ToString();
    var user = users.Verify(req.Username?.Trim() ?? "", req.Password ?? "");
    if (user is null) {
        users.Audit(req.Username?.Trim(), "login-failed", ip);
        return Results.Json(new { error = "Wrong username or password." }, statusCode: 401);
    }
    var identity = new ClaimsIdentity([
        new Claim(ClaimTypes.Name, user.Username), new Claim(ClaimTypes.Role, user.Role),
        new Claim("uid", user.Id.ToString()), new Claim("stamp", user.Stamp)
    ], CookieAuthenticationDefaults.AuthenticationScheme);
    await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
    users.Audit(user.Username, "login", ip);
    return Results.Json(new { home = HomeFor(user.Role) });
}).RequireRateLimiting("login");
app.MapPost("/api/logout", async (HttpContext ctx) => {
    users.Audit(UserOf(ctx), "logout");
    await ctx.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    return Results.Ok();
});
app.MapGet("/api/me", (HttpContext ctx) => {
    var me = users.Find(UserIdOf(ctx));
    return me is null ? Results.StatusCode(401) : Results.Json(new { me.Username, me.DisplayName, me.Role, home = HomeFor(me.Role) });
});
app.MapPost("/api/me/password", async (HttpContext ctx, PasswordChange req) => {
    var id = UserIdOf(ctx);
    if (!users.CheckPassword(id, req.CurrentPassword ?? "")) return Results.BadRequest("Current password is wrong.");
    try { users.SetPassword(id, req.NewPassword ?? ""); }
    catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }
    users.Audit(UserOf(ctx), "password-changed");
    // Re-issue this browser's cookie with the new stamp; other sessions are signed out.
    var me = users.Find(id)!;
    var identity = new ClaimsIdentity([
        new Claim(ClaimTypes.Name, me.Username), new Claim(ClaimTypes.Role, me.Role),
        new Claim("uid", me.Id.ToString()), new Claim("stamp", me.Stamp)
    ], CookieAuthenticationDefaults.AuthenticationScheme);
    await ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
    return Results.Ok();
});

// ---- User management (admin only, enforced above) ----
IResult UserChange(HttpContext ctx, Action change, string action, string detail) {
    try { change(); }
    catch (ArgumentException ex) { return Results.BadRequest(ex.Message); }
    catch (KeyNotFoundException ex) { return Results.NotFound(ex.Message); }
    users.Audit(UserOf(ctx), action, detail);
    return Results.Ok();
}
string NameOf(long id) => users.Find(id)?.Username ?? "#" + id;
app.MapGet("/api/users", () => Results.Json(users.List()));
app.MapPost("/api/users", (HttpContext ctx, NewUser req) =>
    UserChange(ctx, () => users.Create(req.Username?.Trim() ?? "", req.DisplayName, req.Role ?? "", req.Password ?? ""), "user-created", $"{req.Username?.Trim()} as {req.Role}"));
app.MapPost("/api/users/{id:long}/role", (HttpContext ctx, long id, RoleChange req) =>
    id == UserIdOf(ctx) ? Results.BadRequest("You cannot change your own role.")
    : UserChange(ctx, () => users.SetRole(id, req.Role ?? ""), "role-changed", $"{NameOf(id)} → {req.Role}"));
app.MapPost("/api/users/{id:long}/password", (HttpContext ctx, long id, PasswordReset req) =>
    UserChange(ctx, () => users.SetPassword(id, req.Password ?? ""), "password-reset", NameOf(id)));
app.MapPost("/api/users/{id:long}/disabled", (HttpContext ctx, long id, DisableChange req) =>
    id == UserIdOf(ctx) ? Results.BadRequest("You cannot disable your own account.")
    : UserChange(ctx, () => users.SetDisabled(id, req.Disabled), req.Disabled ? "user-disabled" : "user-enabled", NameOf(id)));
app.MapDelete("/api/users/{id:long}", (HttpContext ctx, long id) => {
    if (id == UserIdOf(ctx)) return Results.BadRequest("You cannot delete your own account.");
    var name = NameOf(id);
    return UserChange(ctx, () => users.Delete(id), "user-deleted", name);
});
app.MapGet("/api/audit", (int? limit) => Results.Json(users.RecentAudit(limit ?? 200)));

var path = Path.Combine(dataDir, "seistimer-state.json");
var gate = new object();
Operation state = new();
Operation? resetSnapshot = null;
var subscribers = new ConcurrentDictionary<Guid, Channel<string>>();
void BroadcastState() {
    var payload = JsonSerializer.Serialize(state, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    foreach (var channel in subscribers.Values) channel.Writer.TryWrite(payload);
}
app.MapGet("/api/stream", async (HttpContext ctx) => {
    using var streamCts = CancellationTokenSource.CreateLinkedTokenSource(ctx.RequestAborted, app.Lifetime.ApplicationStopping);
    var streamToken = streamCts.Token;
    ctx.Response.Headers.CacheControl = "no-cache, no-transform";
    ctx.Response.Headers.ContentType = "text/event-stream";
    ctx.Response.Headers.Connection = "keep-alive";
    ctx.Response.Headers["X-Accel-Buffering"] = "no"; // Nginx: pass live updates through immediately.
    var id = Guid.NewGuid();
    var channel = Channel.CreateBounded<string>(new BoundedChannelOptions(2) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
    subscribers[id] = channel;
    try {
        string initial;
        lock (gate) initial = JsonSerializer.Serialize(state, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        await ctx.Response.WriteAsync("data: " + initial + "\n\n", streamToken);
        await ctx.Response.Body.FlushAsync(streamToken);
        while (!streamToken.IsCancellationRequested) {
            using var waitCts = CancellationTokenSource.CreateLinkedTokenSource(streamToken);
            var read = channel.Reader.ReadAsync(waitCts.Token).AsTask();
            var heartbeat = Task.Delay(TimeSpan.FromSeconds(30), waitCts.Token);
            var winner = await Task.WhenAny(read, heartbeat);
            if (winner == read) {
                var update = await read;
                waitCts.Cancel();
                await ctx.Response.WriteAsync("data: " + update + "\n\n", streamToken);
            } else {
                waitCts.Cancel();
                try { await read; } catch (OperationCanceledException) { }
                await ctx.Response.WriteAsync("event: clock\ndata: " + DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + "\n\n", streamToken);
            }
            await ctx.Response.Body.FlushAsync(streamToken);
        }
    } catch (OperationCanceledException) { } catch (IOException) { }
    finally { subscribers.TryRemove(id, out _); channel.Writer.TryComplete(); }
});
var allowed = new HashSet<string> { "pre", "gunners", "ss", "ecr6", "ecr12", "ecr18", "ecr24", "full", "sol" };
var profilesPath = Path.Combine(dataDir, "seistimer-profiles.json");
if (!File.Exists(profilesPath)) {
    using var defaults = typeof(Operation).Assembly.GetManifestResourceStream("SeisTimer.FactoryProfiles.json") ?? throw new InvalidOperationException("Factory profiles missing.");
    using var output = new FileStream(profilesPath, FileMode.CreateNew);
    defaults.CopyTo(output);
}
var profiles = new Dictionary<string, TimingProfile>();
try { if (File.Exists(profilesPath)) profiles = JsonSerializer.Deserialize<Dictionary<string, TimingProfile>>(File.ReadAllText(profilesPath), new JsonSerializerOptions(JsonSerializerDefaults.Web)) ?? throw new InvalidDataException("Empty profiles file"); } catch (Exception ex) { throw new InvalidDataException("Cannot read saved profiles at " + profilesPath + ". Original file preserved. " + ex.Message, ex); }
var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true };
try { state = File.Exists(path) ? JsonSerializer.Deserialize<Operation>(File.ReadAllText(path), json) ?? new() : new(); }
catch { state = new(); }
void SaveProfiles() { var tmp = profilesPath + ".tmp"; File.WriteAllText(tmp, JsonSerializer.Serialize(profiles, json)); File.Move(tmp, profilesPath, true); }
void InitRepeats() {
    var zone = state.UseUtc ? TimeZoneInfo.Utc : TimeZoneInfo.Local;
    var now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone);
    foreach (var e in state.Events.Where(e => e.Enabled && e.Anchor == "Repeat")) {
        if (!state.RepeatStarts.ContainsKey(e.Id) && TimeOnly.TryParseExact(e.FirstTime, "HH:mm", out var t)) {
            var wall = DateTime.SpecifyKind(now.Date.Add(t.ToTimeSpan()), DateTimeKind.Unspecified);
            if (wall < now.DateTime) wall = wall.AddDays(1);
            while (zone.IsInvalidTime(wall)) wall = wall.AddMinutes(1);
            state.RepeatStarts[e.Id] = new DateTimeOffset(wall, zone.GetUtcOffset(wall));
        }
    }
    UpdateRepeats();
}
void UpdateRepeats() {
    state.RepeatDates.Clear();
    foreach (var e in state.Events.Where(e => e.Enabled && e.Anchor == "Repeat" && e.RepeatMinutes > 0)) {
        if (!state.RepeatStarts.TryGetValue(e.Id, out var date)) continue;
        int pending = 0;
        for (int i = 0; pending < 4; i++) {
            var id = e.Id + "~" + i;
            if (state.Actual.TryGetValue(id, out var actual)) { if (e.FromActual) date = actual; }
            else { state.RepeatDates[id] = date; pending++; }
            date = date.AddMinutes(e.RepeatMinutes);
        }
    }
}
void Save() { InitRepeats(); var temp = path + ".tmp"; File.WriteAllText(temp, JsonSerializer.Serialize(state, json)); File.Move(temp, path, true); BroadcastState(); }
app.MapGet("/api/profiles", () => { lock(gate) return Results.Json(profiles, json); });
app.MapPost("/api/profiles/save", (HttpContext ctx, TimingProfile profile) => {
    lock(gate) {
        profile = NormalizeRemovedInterlocks(profile);
        if (!ValidProfile(profile)) return Results.BadRequest("Invalid profile. Check event names, timing ranges and event dependencies.");
        var id = string.IsNullOrWhiteSpace(profile.Id) ? Guid.NewGuid().ToString("N") : profile.Id;
        if (id.Length > 64) return Results.BadRequest("Invalid profile ID");
        if (!string.IsNullOrWhiteSpace(profile.Id) && !profiles.ContainsKey(id)) return Results.NotFound("Saved profile not found. Use Save As New instead.");
        var saved = profile with { Id = id, Name = profile.Name.Trim(), Events = profile.Events.Select(e => e with { Label = e.Label.Trim() }).ToList() };
        var existed = profiles.TryGetValue(id, out var previous);
        profiles[id] = saved;
        try { SaveProfiles(); }
        catch (IOException) {
            if (existed && previous is not null) profiles[id] = previous;
            else profiles.Remove(id);
            return Results.Problem("Could not persist configuration to disk. Previous saved configuration preserved.", statusCode: 500);
        }
        catch (UnauthorizedAccessException) {
            if (existed && previous is not null) profiles[id] = previous;
            else profiles.Remove(id);
            return Results.Problem("Configuration data folder is not writable. Previous saved configuration preserved.", statusCode: 500);
        }
        users.Audit(UserOf(ctx), "profile-saved", saved.Name);
        return Results.Json(saved, json);
    }
});
app.MapDelete("/api/profiles/{id}", (HttpContext ctx, string id) => { lock(gate) { if(!profiles.Remove(id, out var removed)) return Results.NotFound(); SaveProfiles(); users.Audit(UserOf(ctx), "profile-deleted", removed.Name); return Results.Ok(); } });
app.MapPost("/api/profiles/apply/{id}", (HttpContext ctx, string id) => {
    lock(gate) {
        if (!profiles.TryGetValue(id, out var profile)) return Results.NotFound();
        profile = NormalizeRemovedInterlocks(profile);
        if (!ValidProfile(profile)) return Results.BadRequest("Invalid profile dependencies.");
        if (state.Actual.Count > 0) return Results.Conflict("Reset the operation before applying another configuration.");
        state.PreMinutes = profile.PreMinutes; state.SoftMinutes = profile.SoftMinutes; state.MaxSsMinutes = profile.MaxSsMinutes;
        state.WarningSeconds = profile.WarningSeconds; state.PreWatchStartEventId = profile.PreWatchStartEventId; state.ClearanceEventId = profile.ClearanceEventId; state.PreventEventId = profile.PreventEventId; state.Events = profile.Events.Select(e => e with { }).ToList();
        users.Audit(UserOf(ctx), "profile-applied", profile.Name);
        state.ActiveProfileId = id; state.UseUtc = profile.UseUtc; state.RepeatStarts.Clear(); state.RepeatDates.Clear(); if (!state.Events.Any(e => e.Id == "sol" && e.Enabled)) state.Sol = null;
        state.Revision++; Save(); return Results.Json(state, json);
    }
});
// Explicit, atomic replacement of a recorded operation with a saved configuration.
// The browser must obtain separate user confirmation before invoking this endpoint.
app.MapPost("/api/profiles/reset-and-apply/{id}", (HttpContext ctx, string id) => {
    lock (gate) {
        if (!profiles.TryGetValue(id, out var profile)) return Results.NotFound("Saved configuration not found.");
        profile = NormalizeRemovedInterlocks(profile);
        if (!ValidProfile(profile)) return Results.BadRequest("Invalid profile dependencies.");
        users.Audit(UserOf(ctx), "reset-and-apply", profile.Name);
        var old = state;
        state = new Operation {
            Sol = profile.Events.Any(e => e.Id == "sol" && e.Enabled) ? old.Sol : null, UseUtc = profile.UseUtc,
            PreMinutes = profile.PreMinutes,
            SoftMinutes = profile.SoftMinutes,
            MaxSsMinutes = profile.MaxSsMinutes,
            WarningSeconds = profile.WarningSeconds,
            PreWatchStartEventId = profile.PreWatchStartEventId, ClearanceEventId = profile.ClearanceEventId, PreventEventId = profile.PreventEventId,
            Events = profile.Events.Select(e => e with { }).ToList(),
            ActiveProfileId = id,
            Revision = old.Revision + 1
        };
        Save();
        return Results.Json(state, json);
    }
});
bool ValidReferences(List<EventConfig> events) {
    var by = events.ToDictionary(e => e.Id);
    var memo = new Dictionary<string, int>();
    int Resolve(string id, HashSet<string> seen) {
        if (memo.TryGetValue(id, out var n)) return n;
        if (!seen.Add(id) || !by.TryGetValue(id, out var e)) throw new InvalidOperationException();
        var anchor = e.Anchor == "SS" ? "ss" : e.Anchor;
        if (anchor == "Repeat") return memo[id] = 0;
        if (anchor == "SOL" && !by.Values.Any(x => x.Id == "sol" && x.Enabled)) throw new InvalidOperationException();
        if (anchor != "SOL" && (!by.TryGetValue(anchor, out var reference) || !reference.Enabled || reference.Anchor == "Repeat" || e.OffsetMinutes < 0)) throw new InvalidOperationException();
        return memo[id] = e.OffsetMinutes + (anchor == "SOL" ? 0 : Resolve(anchor, seen));
    }
    try { foreach (var e in events.Where(e => e.Enabled)) Resolve(e.Id, new HashSet<string>()); return !by.TryGetValue("sol", out var sol) || sol.Anchor == "SOL" && sol.OffsetMinutes == 0; }
    catch (InvalidOperationException) { return false; }
}
bool ValidProfile(TimingProfile p) => !string.IsNullOrWhiteSpace(p.Name) && p.Name.Length <= 80 && p.PreMinutes is >= 1 and <= 240 && p.SoftMinutes is >= 1 and <= 120 && p.MaxSsMinutes is >= 1 and <= 240 && p.WarningSeconds is >= 0 and <= 3600 && p.Events is { Count: <= 40 } && p.Events.All(e => e.Id is not null && e.Label is not null && e.Id.Length is > 0 and <= 64 && e.Label.Length is > 0 and <= 100 && (!string.IsNullOrWhiteSpace(e.Anchor)) && e.OffsetMinutes is >= -1440 and <= 1440 && (e.Role is "All" or "Main" or "ECR" or "Gunners")) && p.Events.Select(e => e.Id).Distinct().Count() == p.Events.Count && p.Events.All(e => e.Anchor != "Repeat" || (e.RepeatMinutes is >= 1 and <= 10080 && TimeOnly.TryParseExact(e.FirstTime, "HH:mm", out _) && !e.Id.Contains("~"))) && ValidReferences(p.Events) && (p.PreWatchStartEventId is null || p.Events.Any(e => e.Id == p.PreWatchStartEventId && e.Enabled)) && (p.ClearanceEventId is null || p.Events.Any(e => e.Id == p.ClearanceEventId && e.Enabled)) && (p.PreventEventId is null || p.Events.Any(e => e.Id == p.PreventEventId && e.Enabled)) && (p.PreventEventId is null || p.PreWatchStartEventId is not null) && (p.PreventEventId is null || p.PreventEventId != p.PreWatchStartEventId && p.PreventEventId != p.ClearanceEventId);
TimingProfile NormalizeRemovedInterlocks(TimingProfile p) {
    bool Valid(string? id) => string.IsNullOrEmpty(id) || p.Events.Any(e => e.Id == id && e.Enabled && e.Anchor != "Repeat");
    var invalid = !Valid(p.PreWatchStartEventId) || !Valid(p.ClearanceEventId) || !Valid(p.PreventEventId);
    var pre = Valid(p.PreWatchStartEventId) ? p.PreWatchStartEventId : null;
    var clearance = Valid(p.ClearanceEventId) ? p.ClearanceEventId : null;
    var prevent = Valid(p.PreventEventId) ? p.PreventEventId : null;
    var clearanceConfigured = p.Events.Any(e => e.Enabled && (e.Label.Contains("MMO", StringComparison.OrdinalIgnoreCase) || e.Label.Contains("PAM", StringComparison.OrdinalIgnoreCase)) && (e.Label.Contains("clearance", StringComparison.OrdinalIgnoreCase) || e.Label.Contains("confirm", StringComparison.OrdinalIgnoreCase) || e.Label.Contains("clarify", StringComparison.OrdinalIgnoreCase)));
    if (invalid || string.IsNullOrEmpty(pre) || prevent == pre || prevent == clearance || (clearanceConfigured && string.IsNullOrEmpty(clearance))) prevent = null;
    return p with { PreWatchStartEventId = string.IsNullOrEmpty(pre) ? null : pre, ClearanceEventId = string.IsNullOrEmpty(clearance) ? null : clearance, PreventEventId = string.IsNullOrEmpty(prevent) ? null : prevent };
}
InitRepeats();
if (state.RepeatStarts.Count > 0) Save();
app.MapGet("/api/time", () => Results.Json(new { unixMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), zone = TimeZoneInfo.Local.Id, ianaZone = TimeZoneInfo.TryConvertWindowsIdToIanaId(TimeZoneInfo.Local.Id, out var iana) ? iana : TimeZoneInfo.Local.Id }));
app.MapGet("/api/state", () => { lock (gate) return Results.Json(state, json); });
app.MapGet("/api/reset-undo", () => { lock (gate) return Results.Json(new { available = state.Actual.Count == 0 && state.Sol is null && File.Exists(Path.Combine(dataDir, "last-reset.json")) }); });
app.MapPost("/api/command", (HttpContext ctx, Command cmd) => {
    lock (gate) {
        if (cmd.Type == "time-mode") {
            if (cmd.UseUtc is null) return Results.BadRequest("Missing time mode");
            state.UseUtc = cmd.UseUtc.Value;
            if (state.ActiveProfileId is string pid && profiles.TryGetValue(pid, out var prof)) { profiles[pid] = prof with { UseUtc = state.UseUtc }; SaveProfiles(); }
        } else if (cmd.Type == "reset") {
            var old = state;
            // Snapshot is persisted independently to permit Undo after refresh/restart.
            resetSnapshot = JsonSerializer.Deserialize<Operation>(JsonSerializer.Serialize(old, json), json);
            File.WriteAllText(Path.Combine(dataDir, "last-reset.json"), JsonSerializer.Serialize(resetSnapshot, json));
            // Reload the latest saved revision of the active profile for the new line.
            var nextProfile = old.ActiveProfileId is not null && profiles.TryGetValue(old.ActiveProfileId, out var latest) ? latest : null;
            state = new() { Sol = null, UseUtc = nextProfile?.UseUtc ?? old.UseUtc, Revision = old.Revision,
                PreMinutes = nextProfile?.PreMinutes ?? old.PreMinutes,
                SoftMinutes = nextProfile?.SoftMinutes ?? old.SoftMinutes,
                MaxSsMinutes = nextProfile?.MaxSsMinutes ?? old.MaxSsMinutes,
                WarningSeconds = nextProfile?.WarningSeconds ?? old.WarningSeconds,
                PreWatchStartEventId = nextProfile is null ? old.PreWatchStartEventId : nextProfile.PreWatchStartEventId,
                ClearanceEventId = nextProfile is null ? old.ClearanceEventId : nextProfile.ClearanceEventId,
                PreventEventId = nextProfile is null ? old.PreventEventId : nextProfile.PreventEventId,
                Events = (nextProfile?.Events ?? old.Events).Select(e => e with { }).ToList(),
                ActiveProfileId = old.ActiveProfileId };
        } else if (cmd.Type == "undo-reset") {
            var snapshotPath = Path.Combine(dataDir, "last-reset.json");
            if (state.Actual.Count > 0 || state.Sol is not null || state.PreStart is not null || state.SsStart is not null) return Results.Conflict("Undo unavailable: the new operation has changed.");
            var snapshot = resetSnapshot ?? (File.Exists(snapshotPath) ? JsonSerializer.Deserialize<Operation>(File.ReadAllText(snapshotPath), json) : null);
            if (snapshot is null) return Results.Conflict("No reset to undo.");
            snapshot.Revision = state.Revision;
            
            state = snapshot;
            resetSnapshot = null;
            if (File.Exists(snapshotPath)) File.Delete(snapshotPath);
        }
        else if (cmd.Type == "settings") {
            if (cmd.PreMinutes is < 1 or > 240 || cmd.SoftMinutes is < 1 or > 120 || cmd.MaxSsMinutes is < 1 or > 240) return Results.BadRequest("Invalid settings");
            state.PreMinutes = cmd.PreMinutes!.Value; state.SoftMinutes = cmd.SoftMinutes!.Value; state.MaxSsMinutes = cmd.MaxSsMinutes!.Value;
        } else if (cmd.Type == "sol") {
            if (!state.Events.Any(e => e.Id == "sol" && e.Enabled)) return Results.BadRequest("SOL is not configured.");
            if (cmd.Time is null || !TimeOnly.TryParseExact(cmd.Time, "HH:mm", out var solTime)) return Results.BadRequest("Use 24-hour HH:mm time");
            var zone = state.UseUtc ? TimeZoneInfo.Utc : TimeZoneInfo.Local;
            var now = TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, zone);
            var active = state.PreStart is not null || state.SsStart is not null;
            var date = active ? TimeZoneInfo.ConvertTime(state.Sol ?? state.PreStart ?? state.SsStart ?? now, zone).Date : now.Date;
            var wall = DateTime.SpecifyKind(date.Add(solTime.ToTimeSpan()), DateTimeKind.Unspecified);
            if (zone.IsInvalidTime(wall)) return Results.BadRequest("Invalid local time");
            var candidate = new DateTimeOffset(wall, zone.GetUtcOffset(wall));
            if (!active && candidate < now) { wall = wall.AddDays(1); if (zone.IsInvalidTime(wall)) return Results.BadRequest("Invalid local time"); candidate = new DateTimeOffset(wall, zone.GetUtcOffset(wall)); }
            state.Sol = candidate;
        } else if (cmd.Type == "correct") {
            if (cmd.EventId is null || !(allowed.Contains(cmd.EventId) || state.Events.Any(e => e.Id == cmd.EventId)) || cmd.Time is null || !DateTimeOffset.TryParse(cmd.Time, out var corrected)) return Results.BadRequest("Invalid event correction");
            if (!state.Actual.ContainsKey(cmd.EventId)) return Results.BadRequest("Event has not been recorded");
            if (corrected > DateTimeOffset.UtcNow)
                return Results.Conflict("A recorded event cannot be corrected to a future time.");
            // Standalone timer correction does not create or modify clearance records.
            bool standaloneSsCorrection = cmd.EventId == "ss" && state.SsStart is not null
                && state.ExternalPreWatchClearanceAcknowledgedAt is not null
                && state.PreStart is null && !state.Actual.ContainsKey("pre")
                && (state.PreWatchStartEventId is null || !state.Actual.ContainsKey(state.PreWatchStartEventId));
            if (cmd.EventId == state.PreventEventId && !standaloneSsCorrection) {
                if (state.PreWatchStartEventId is null || !state.Actual.TryGetValue(state.PreWatchStartEventId, out var watchStart))
                    return Results.Conflict("Correction requires a recorded pre-watch start. External clearance records require separate review.");
                if (state.ClearanceEventId is not null) {
                    if (!state.Actual.TryGetValue(state.ClearanceEventId, out var clearanceAt))
                        return Results.Conflict("Recorded MMO/PAM clearance is missing.");
                    if (corrected < clearanceAt) {
                        // A minute-only correction may coincide with clearance only if the
                        // previously recorded start establishes the order. Keep exact clearance
                        // as the earliest effective instant, rather than inventing earlier seconds.
                        bool sameMinute = corrected.UtcDateTime.Ticks / TimeSpan.TicksPerMinute == clearanceAt.UtcDateTime.Ticks / TimeSpan.TicksPerMinute;
                        if (!sameMinute || state.Actual[cmd.EventId] < clearanceAt)
                            return Results.Conflict("Corrected start is before recorded MMO/PAM clearance.");
                        corrected = clearanceAt;
                    }
                }
                if (corrected < watchStart.AddMinutes(state.PreMinutes))
                    return Results.Conflict("Corrected start is before the minimum MMO/PAM pre-watch elapsed.");
            }
            // Corrections to prerequisite records must not invalidate an already recorded protected start.
            if (state.PreventEventId is string protectedId && state.Actual.TryGetValue(protectedId, out var protectedAt)) {
                if (cmd.EventId == state.PreWatchStartEventId && corrected.AddMinutes(state.PreMinutes) > protectedAt)
                    return Results.Conflict("Corrected pre-watch would invalidate the recorded protected start.");
                if (cmd.EventId == state.ClearanceEventId && corrected > protectedAt)
                    return Results.Conflict("Corrected clearance would occur after the recorded protected start.");
            }
            state.Corrections.Add(new Correction(cmd.EventId, state.Actual[cmd.EventId], corrected, DateTimeOffset.Now));
            state.Actual[cmd.EventId] = corrected;
            if (cmd.EventId == "pre") state.PreStart = corrected;
            if (cmd.EventId == "ss") state.SsStart = corrected;
        } else if (cmd.Type == "start-ss-external") {
            // Operator attests that required external pre-watch/clearance took place.
            // This is not a fabricated pre-watch event or a bypass of an active in-app watch.
            if (!state.Events.Any(e => e.Id == "ss" && e.Enabled)) return Results.BadRequest("SS is not configured.");
            if (state.PreStart is not null || state.Actual.ContainsKey("pre") ||
                (state.PreWatchStartEventId is not null && state.Actual.ContainsKey(state.PreWatchStartEventId)))
                return Results.Conflict("Pre-watch has already been recorded in SeisTimer. Use the normal interlock.");
            if (state.SsStart is not null || state.Actual.ContainsKey("ss"))
                return Results.Conflict("Soft Start is already recorded.");
            if (state.Actual.Count > 0 || state.Sol is not null)
                return Results.Conflict("External Soft Start is available only for a new operation without SOL or recorded events.");
            if (cmd.ExternalClearanceConfirmed != true)
                return Results.BadRequest("Explicit external MMO/PAM clearance acknowledgement is required.");
            var startedAt = DateTimeOffset.Now;
            state.ExternalPreWatchClearanceAcknowledgedAt = startedAt;
            state.Actual["ss"] = startedAt;
            state.SsStart = startedAt;
        } else if (cmd.Type == "complete") {
            if (cmd.EventId is null || !(state.Events.Any(e => e.Id == cmd.EventId && e.Enabled && e.Anchor != "Repeat") || state.RepeatDates.ContainsKey(cmd.EventId))) return Results.BadRequest("Unknown event");
            if (state.Actual.ContainsKey(cmd.EventId)) return Results.Conflict("Event already completed.");
            if (state.RepeatDates.ContainsKey(cmd.EventId)) {
                var prefix = cmd.EventId.Split('~')[0] + "~";
                if (state.RepeatDates.Keys.First(k => k.StartsWith(prefix, StringComparison.Ordinal)) != cmd.EventId) return Results.Conflict("Complete the earliest occurrence first.");
            }
            if (state.PreventEventId is not null && cmd.EventId == state.PreventEventId) {
                if (state.PreWatchStartEventId is null || !state.Actual.TryGetValue(state.PreWatchStartEventId, out var watchStart))
                    return Results.Conflict("Pre-watch start has not been confirmed.");
                if (DateTimeOffset.Now < watchStart.AddMinutes(state.PreMinutes))
                    return Results.Conflict("Minimum MMO/PAM pre-watch has not elapsed.");
                if (state.ClearanceEventId is not null && !state.Actual.ContainsKey(state.ClearanceEventId))
                    return Results.Conflict("MMO/PAM clearance event has not been confirmed.");
            }
            var at = cmd.Time is not null && DateTimeOffset.TryParse(cmd.Time, out var parsed) ? parsed : DateTimeOffset.Now;
            state.Actual[cmd.EventId] = at;
            if (cmd.EventId == "pre") state.PreStart = at;
            if (cmd.EventId == "ss") state.SsStart = at;
        } else if (cmd.Type == "undo") {
            if (cmd.EventId is null || !(allowed.Contains(cmd.EventId) || state.Events.Any(e => e.Id == cmd.EventId))) return Results.BadRequest("Unknown event");
            state.Actual.Remove(cmd.EventId);
            if (cmd.EventId == "pre") state.PreStart = null;
            if (cmd.EventId == "ss") { state.SsStart = null; state.ExternalPreWatchClearanceAcknowledgedAt = null; }
        } else return Results.BadRequest("Unknown command");
        if (cmd.Type != "reset" && cmd.Type != "undo-reset") {
            resetSnapshot = null;
            var snapshotPath = Path.Combine(dataDir, "last-reset.json");
            if (File.Exists(snapshotPath)) File.Delete(snapshotPath);
        }
        users.Audit(UserOf(ctx), "command:" + cmd.Type, string.Join(" ", new[] { cmd.EventId, cmd.Time, cmd.UseUtc?.ToString() }.Where(x => !string.IsNullOrEmpty(x))));
        state.Revision++; Save(); return Results.Json(state, json);
    }
});
app.MapGet("/health", () => new { application = "SeisTimer", status = "Running", serverTime = DateTimeOffset.UtcNow });
app.Run();
return 0;

public record LoginRequest(string? Username, string? Password);
public record PasswordChange(string? CurrentPassword, string? NewPassword);
public record NewUser(string? Username, string? DisplayName, string? Role, string? Password);
public record RoleChange(string? Role);
public record PasswordReset(string? Password);
public record DisableChange(bool Disabled);
public record Command(string Type, string? EventId = null, string? Time = null, int? PreMinutes = null, int? SoftMinutes = null, int? MaxSsMinutes = null, bool? ExternalClearanceConfirmed = null, bool? UseUtc = null);
public record EventConfig(string Id, string Label, string Anchor, int OffsetMinutes, string Role, bool Enabled = true, int RepeatMinutes = 0, string FirstTime = "00:00", bool FromActual = false);
public record TimingProfile(string Id, string Name, int PreMinutes, int SoftMinutes, int MaxSsMinutes, int WarningSeconds, List<EventConfig> Events, string? PreWatchStartEventId = null, string? ClearanceEventId = null, string? PreventEventId = null, bool UseUtc = true);
public record Correction(string EventId, DateTimeOffset Previous, DateTimeOffset Updated, DateTimeOffset RecordedAt);
public class Operation {
    public bool UseUtc { get; set; } = true;
    public Dictionary<string, DateTimeOffset> RepeatStarts { get; set; } = new();
    public Dictionary<string, DateTimeOffset> RepeatDates { get; set; } = new();
    public DateTimeOffset? Sol { get; set; } = null;
    public DateTimeOffset? PreStart { get; set; }
    public DateTimeOffset? SsStart { get; set; }
    public DateTimeOffset? ExternalPreWatchClearanceAcknowledgedAt { get; set; }
    public int PreMinutes { get; set; } = 30;
    public int SoftMinutes { get; set; } = 24;
    public int MaxSsMinutes { get; set; } = 50;
    public List<Correction> Corrections { get; set; } = new();
    public int WarningSeconds { get; set; } = 60;
    public string? ActiveProfileId { get; set; }
    public string? PreWatchStartEventId { get; set; }
    public string? ClearanceEventId { get; set; }
    public string? PreventEventId { get; set; }
    public List<EventConfig> Events { get; set; } = Defaults();
    public static List<EventConfig> Defaults() => new() {
      new("pre", "Start Pre-watch", "SOL", -60, "All"),
      new("gunners", "Call Gunners", "SOL", -35, "Gunners"),
      new("ss", "Call MMO / SS Start", "SOL", -30, "All"),
      new("ecr6", "Call ECR", "SS", 6, "ECR"),
      new("ecr12", "Call ECR", "SS", 12, "ECR"),
      new("ecr18", "Call ECR", "SS", 18, "ECR"),
      new("ecr24", "Call ECR", "SS", 24, "ECR"),
      new("full", "Call MMO / Full volume", "SS", 24, "All"),
      new("sol", "SOL", "SOL", 0, "All")
    };
    public int Revision { get; set; }
    public Dictionary<string, DateTimeOffset> Actual { get; set; } = new();
}
