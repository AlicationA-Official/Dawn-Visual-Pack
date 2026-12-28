#include <native/FpsLog.h>
#include <cstdio>
#include <cstdlib>

#define REQUIRE(expr) do { if (!(expr)) { std::printf("FAIL %d: %s\n", __LINE__, #expr); return 1; } } while (0)

int main()
{
    bsv::HudFormat hud;
    using A = bsv::HudAction;
    REQUIRE(hud.Observe(1, 28) == A::Use);
    REQUIRE(hud.Observe(2, 10) == A::Omit);
    REQUIRE(hud.Observe(3, 10) == A::Omit);
    REQUIRE(hud.Observe(4, 28) == A::Use);
    REQUIRE(hud.Observe(5, 10) == A::Omit);
    REQUIRE(hud.Observe(7, 10) == A::Omit);
    REQUIRE(hud.Observe(8, 10) == A::Omit);
    REQUIRE(hud.Observe(9, 10) == A::Reconfigure);
    REQUIRE(hud.Observe(10, 10) == A::Use);
    for (unsigned i = 11; i < 10000; ++i)
        REQUIRE(hud.Observe(i, i % 2 ? 28 : 10) != A::Reconfigure);
    REQUIRE(bsv::CanRetain(32ull << 20, 1, 1, 1));
    REQUIRE(!bsv::CanRetain(33ull << 20, 1, 1, 1));
    REQUIRE(!bsv::CanRetain(1024, 1, 1, 4));
    REQUIRE(!bsv::CanRetain(1024, 1, 2, 1));
    REQUIRE(!bsv::CanRetain(1024, 3, 1, 1));

    bsv::FrameTimes times;
    times.Begin(0);
    double t = 0;
    for (int i = 0; i < 1000; ++i)
        times.Present(t += i % 100 ? 20.0 : (i % 200 ? 90.0 : 110.0));
    REQUIRE(times.worst == 110 && times.over50 == 10 && std::abs(times.Low() - 10.0) < 1e-6);
    times.Begin(1000);
    REQUIRE(times.Low() == 0 && times.count == 0 && times.worst == 0);
    native::fpslog::Tracker tracker;
    native::fpslog::Settings s;
    s.fgEnabled = true;
    s.fgCount = 3;
    native::fpslog::Live live {};
    live.fgRunning = true;
    live.fgMultiplier = 3;
    live.shownTotal = 0;
    tracker.OnPresent(0, s, live);
    tracker.OnPresent(1000, s, live);
    std::optional<std::string> line;
    for (int i = 1; i <= 150; ++i)
    {
        live.shownTotal = i * 3;
        line = tracker.OnPresent(1000 + 20 * i, s, live);
    }
    REQUIRE(line && line->find("game 50.0, shown 150.0") != std::string::npos);
    REQUIRE(tracker.latest.low == 50 && tracker.latest.avg == 20 && tracker.latest.seconds == 3);
    s.fgCount = 2;
    tracker.OnPresent(4020, s, live);
    REQUIRE(tracker.latest.seconds == 0);
    std::puts("BSV061: HUD transitions, cache limits, 1% low, real vs generated frames and reset OK");
    return 0;
}
