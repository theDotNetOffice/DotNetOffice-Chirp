"""
Records the real DotNetOffice Chirp app for the Part B video (runs on a GitHub Actions machine).
For every step: switch the step, drive the app with a headless browser (real screen recordings),
run the k6 load tests while taking a dashboard screenshot every second, and save k6 outputs.
Output: capture/out/<clip>/... (frames as JPEG, videos as WebM, text outputs).
"""
import json, os, subprocess, sys, threading, time, urllib.request
from pathlib import Path
from playwright.sync_api import sync_playwright

ROOT = Path(__file__).resolve().parent.parent
OUT = ROOT / "capture" / "out"
OUT.mkdir(parents=True, exist_ok=True)
BASE = "http://localhost:8080"
VIEW = {"width": 1920, "height": 1080}
LOG = open(OUT / "log.txt", "a")


def log(*a):
    s = time.strftime("%H:%M:%S ") + " ".join(str(x) for x in a)
    print(s, flush=True); LOG.write(s + "\n"); LOG.flush()


def sh(cmd, check=True, capture=False, timeout=900):
    log("$", cmd)
    r = subprocess.run(cmd, shell=True, cwd=ROOT, text=True, capture_output=capture, timeout=timeout)
    if check and r.returncode != 0:
        log("FAILED", r.returncode, (r.stderr or "")[-500:] if capture else "")
    return r


def get(path, timeout=3):
    with urllib.request.urlopen(BASE + path, timeout=timeout) as r:
        return json.loads(r.read() or b"null")


def set_step(n):
    env = (ROOT / ".env").read_text().splitlines()
    env = [f"CHIRP_STEP={n}" if l.startswith("CHIRP_STEP=") else l for l in env]
    (ROOT / ".env").write_text("\n".join(env) + "\n")
    sh("docker compose up -d --force-recreate api1 api2")
    sh("docker compose exec -T redis redis-cli FLUSHALL", check=False)
    for _ in range(120):
        try:
            if get("/api/step")["step"] == n: break
        except Exception: pass
        time.sleep(1)
    time.sleep(4)   # startup jobs (Bloom filter, warming)
    log("STEP", n, get("/api/step"))


class Dashboard:
    """Takes a dashboard screenshot every second into a folder while a test runs."""
    def __init__(self, browser, folder):
        self.dir = OUT / folder; self.dir.mkdir(parents=True, exist_ok=True)
        self.ctx = browser.new_context(viewport=VIEW, device_scale_factor=1)
        self.page = self.ctx.new_page()
        self.page.goto(BASE + "/dashboard"); self.page.wait_for_timeout(2500)
        self.stop = False; self.n = 0; self.t0 = time.time(); self.times = []

    def run_for(self, proc_or_seconds):
        """Capture until the k6 process ends (or for N seconds)."""
        deadline = time.time() + proc_or_seconds if isinstance(proc_or_seconds, (int, float)) else None
        while True:
            t = time.time()
            self.page.screenshot(path=str(self.dir / f"f{self.n:05d}.jpg"), type="jpeg", quality=82)
            self.times.append(round(t - self.t0, 2)); self.n += 1
            if deadline and t > deadline: break
            if not deadline and proc_or_seconds.poll() is not None: break
            time.sleep(max(0, 1.0 - (time.time() - t)))
        # a few extra seconds so the charts show the end
        for _ in range(4):
            t = time.time()
            self.page.screenshot(path=str(self.dir / f"f{self.n:05d}.jpg"), type="jpeg", quality=82)
            self.times.append(round(t - self.t0, 2)); self.n += 1
            time.sleep(max(0, 1.0 - (time.time() - t)))
        (self.dir / "times.json").write_text(json.dumps(self.times))
        self.ctx.close()


def k6(test, folder, env=()):
    d = OUT / folder; d.mkdir(parents=True, exist_ok=True)
    e = " ".join(f"-e {x}" for x in env)
    cmd = f"docker compose --profile tools run --rm k6 run {e} /scripts/{test}.js"
    log("$", cmd)
    f = open(d / "k6.txt", "w")
    f.write(f"PS C:\\DotNetOffice-Chirp> .\\scripts\\load-test.ps1 {test}" + (" -Env " + ",".join(env) if env else "") + "\n")
    f.flush()
    return subprocess.Popen(cmd, shell=True, cwd=ROOT, stdout=f, stderr=subprocess.STDOUT, text=True)


def load_clip(browser, test, folder, env=(), during=None):
    """Run a k6 test with the dashboard recorded every second."""
    dash = Dashboard(browser, folder)
    p = k6(test, folder, env)
    if during:
        threading.Thread(target=during, daemon=True).start()
    dash.run_for(p)
    p.wait()
    log("done", folder, "frames", dash.n)


def ui_clip(browser, folder, actions):
    """A real screen recording of the app (WebM) while `actions(page)` runs."""
    d = OUT / folder; d.mkdir(parents=True, exist_ok=True)
    ctx = browser.new_context(viewport=VIEW, record_video_dir=str(d), record_video_size=VIEW)
    page = ctx.new_page()
    try:
        actions(page)
    except Exception as ex:
        log("UI clip error", folder, ex)
    page.wait_for_timeout(1500)
    ctx.close()
    vids = sorted(d.glob("*.webm"))
    if vids: vids[-1].rename(d / "screen.webm")
    log("ui clip", folder)


def shot(page, folder, name):
    d = OUT / folder; d.mkdir(parents=True, exist_ok=True)
    page.screenshot(path=str(d / f"{name}.png"))


# ---------------- UI scenarios ----------------
def tour(page):
    page.goto(BASE + "/"); page.wait_for_timeout(3000)
    page.get_by_text("Refresh feed").click(); page.wait_for_timeout(2500)
    page.get_by_text("Refresh feed").click(); page.wait_for_timeout(2500)
    page.mouse.move(150, 600); page.wait_for_timeout(2000)
    shot(page, "B00_tour_app", "home")
    page.get_by_text("Cache Dashboard").click(); page.wait_for_timeout(6000)
    shot(page, "B00_tour_app", "dashboard")


def social(page):
    """The app as a user sees it: post, like, retweet, reply."""
    page.goto(BASE + "/"); page.wait_for_timeout(3500)
    page.mouse.move(700, 300)
    box = page.locator("textarea").first
    box.click(); page.wait_for_timeout(400)
    box.type("Learning caching with The DotNet Office 🚀 #systemdesign", delay=55); page.wait_for_timeout(600)
    page.get_by_role("button", name="Chirp").click(); page.wait_for_timeout(2500)
    shot(page, "B00_social", "posted")
    posts = page.locator("article.post")
    target = posts.nth(1)
    target.locator("button.like").hover(); page.wait_for_timeout(500)
    target.locator("button.like").click(); page.wait_for_timeout(1200)
    target.locator("button.rt").hover(); page.wait_for_timeout(500)
    target.locator("button.rt").click(); page.wait_for_timeout(1200)
    target.locator("button.act").first.click(); page.wait_for_timeout(2500)
    inp = target.locator(".comments input")
    inp.click(); inp.type("Great example of cache-aside!", delay=55); page.wait_for_timeout(500)
    target.get_by_role("button", name="Reply").click(); page.wait_for_timeout(3000)
    shot(page, "B00_social", "replied")
    page.mouse.wheel(0, 500); page.wait_for_timeout(2000)


def stale_demo(page, folder):
    page.goto(BASE + "/profile/21"); page.wait_for_timeout(2500)
    page.get_by_text("Read profile 10 times").click(); page.wait_for_timeout(2500)
    page.get_by_placeholder("New bio").fill(f"Learning caching with The DotNet Office ({folder[:3]})")
    page.wait_for_timeout(800)
    page.get_by_role("button", name="Save").click(); page.wait_for_timeout(1500)
    page.get_by_text("Read profile 10 times").click(); page.wait_for_timeout(3500)
    shot(page, folder, "reads")
    page.wait_for_timeout(2000)


def open_post(page, pid, times):
    box = page.get_by_placeholder("e.g. 12345 or 99999999")
    box.fill(str(pid)); page.wait_for_timeout(600)
    for _ in range(times):
        page.get_by_role("button", name="Open", exact=True).click(); page.wait_for_timeout(1600)


def post_demo(page, folder):
    page.goto(BASE + "/"); page.wait_for_timeout(2500)
    open_post(page, 12345, 2)
    open_post(page, 99999999, 3)
    shot(page, folder, "posts")


def home_clicks(page, folder, n=6):
    page.goto(BASE + "/"); page.wait_for_timeout(2500)
    for _ in range(n):
        page.get_by_text("Load whole page").click(); page.wait_for_timeout(2600)
    shot(page, folder, "home")


def headers(path, uid):
    req = urllib.request.Request(BASE + path, headers={"X-User-Id": str(uid)})
    with urllib.request.urlopen(req, timeout=10) as r:
        r.read()
        return r.status, {k: v for k, v in r.headers.items()}


def run12(b):
    """STEP 12 bonus: edge cache, write-behind likes, our own LRU."""
    set_step(11)
    load_clip(b, "likes", "B13_step11_likes_before", env=("DURATION=35s",))
    likes = lambda: sh("docker compose exec -T postgres psql -U chirp -d chirp -tAc 'select likes from posts where id=1'", check=False, capture=True).stdout.strip()
    (OUT / "B13_step11_likes_before" / "db.txt").write_text(f"likes_after {likes()}\n")
    set_step(12)
    # the edge cache, by hand: two requests, look at the headers
    txt = ""
    for i in range(2):
        st, h = headers("/api/trending", 100 + i)
        txt += f"PS C:\\DotNetOffice-Chirp> curl.exe -sI http://localhost:8080/api/trending\nHTTP/1.1 {st} OK\n"
        for k in ("Cache-Control", "X-Edge-Cache", "X-Served-By", "X-Cache", "X-Elapsed-Ms"):
            if k in h: txt += f"{k}: {h[k]}\n"
        txt += "\n"; time.sleep(0.5)
    d = OUT / "B13_step12_edge_curl"; d.mkdir(parents=True, exist_ok=True); (d / "curl.txt").write_text(txt)
    load_clip(b, "edge", "B13_step12_edge", env=("DURATION=40s",))
    before = likes()
    load_clip(b, "likes", "B13_step12_likes", env=("DURATION=35s",))
    time.sleep(3)
    r = sh("docker compose logs --no-log-prefix api1 api2 2>&1 | grep 'write-behind' | tail -6", check=False, capture=True)
    (OUT / "B13_step12_likes" / "db.txt").write_text(f"likes_before {before}\nlikes_after {likes()}\n")
    (OUT / "B13_step12_likes" / "flush_log.txt").write_text(r.stdout or "")
    load_clip(b, "lru", "B13_step12_lru", env=("DURATION=40s",))
    try: (OUT / "B13_step12_lru" / "metrics.json").write_text(json.dumps([get("/m1/api/metrics"), get("/m2/api/metrics")]))
    except Exception as ex: log("metrics", ex)


def main():
    only = set(sys.argv[1:])
    sh("docker compose up -d --build")
    log("waiting for the seed")
    for _ in range(200):
        try:
            urllib.request.urlopen(BASE + "/api/trending", timeout=3); break
        except Exception: time.sleep(3)

    with sync_playwright() as pw:
        b = pw.chromium.launch()

        def want(x): return not only or x in only

        if only and only <= {"12", "11r", "social"}:
            if "11r" in only:   # re-record the Redis outage (step 10 vs step 11)
                set_step(10)
                def outage():
                    time.sleep(20); sh("docker compose stop redis", check=False)
                    time.sleep(20); sh("docker compose start redis", check=False)
                load_clip(b, "mixed", "B12_step11_before", env=("DURATION=60s",), during=outage)
                set_step(11)
                load_clip(b, "mixed", "B12_step11_after", env=("DURATION=60s",), during=outage)
            if "social" in only:
                set_step(3)
                ui_clip(b, "B00_social", social)
            if "12" in only: run12(b)
            b.close(); log("ALL DONE"); return

        # ---------- STEP 0 ----------
        set_step(0)
        if want("0"):
            ui_clip(b, "B00_tour_app", tour)
            load_clip(b, "feed", "B01_step0_load")
        # ---------- STEP 1 ----------
        set_step(1)
        if want("1"):
            load_clip(b, "feed", "B02_step1_load")
            ui_clip(b, "B02_step1_stale", lambda p: stale_demo(p, "B02_step1_stale"))
        # ---------- STEP 2 ----------
        set_step(2)
        if want("2"):
            ui_clip(b, "B03_step2_stale", lambda p: stale_demo(p, "B03_step2_stale"))
            load_clip(b, "trending", "B03_step2_trending", env=("DURATION=40s",))
        # ---------- STEP 3 ----------
        set_step(3)
        if want("3"):
            load_clip(b, "trending", "B04_step3_trending", env=("DURATION=40s",))
        # ---------- STEP 4 ----------
        set_step(4)
        if want("4"):
            ui_clip(b, "B05_step4_warm", lambda p: (p.goto(BASE + "/dashboard"), p.wait_for_timeout(2500),
                                                    p.get_by_text("Warm cache").click(), p.wait_for_timeout(3000),
                                                    p.goto(BASE + "/"), p.wait_for_timeout(4000)))
            sh("curl -s -X POST localhost:8080/api/admin/warm", check=False)
            load_clip(b, "avalanche", "B05_step4_avalanche", env=("DURATION=130s",))
        # ---------- STEP 5 ----------
        set_step(5)
        if want("5"):
            load_clip(b, "trending", "B06_step5_trending", env=("DURATION=40s",))
            load_clip(b, "herd", "B07_step6_before")
        # ---------- STEP 6 ----------
        set_step(6)
        if want("6"):
            load_clip(b, "herd", "B07_step6_after", env=("RETRY=jitter",))
        # ---------- STEP 7 ----------
        set_step(7)
        if want("7"):
            sh("curl -s -X POST localhost:8080/api/admin/warm", check=False)
            load_clip(b, "avalanche", "B08_step7_avalanche", env=("DURATION=130s",))
            ui_clip(b, "B09_step8_manual", lambda p: post_demo(p, "B09_step8_manual"))
            load_clip(b, "penetration", "B09_step8_before", env=("DURATION=35s",))
        # ---------- STEP 8 ----------
        set_step(8)
        if want("8"):
            load_clip(b, "penetration", "B09_step8_after_repeat", env=("FAKE=repeat", "DURATION=30s"))
            load_clip(b, "penetration", "B09_step8_after_random", env=("DURATION=30s",))
            ui_clip(b, "B09_step8_manual_after", lambda p: post_demo(p, "B09_step8_manual_after"))
            ui_clip(b, "B10_step9_before", lambda p: home_clicks(p, "B10_step9_before"))
            load_clip(b, "home", "B10_step9_before_load", env=("DURATION=40s",))
        # ---------- STEP 9 ----------
        set_step(9)
        if want("9"):
            ui_clip(b, "B10_step9_after", lambda p: home_clicks(p, "B10_step9_after"))
            load_clip(b, "home", "B10_step9_after_load", env=("DURATION=40s",))
        # ---------- STEP 10 ----------
        set_step(10)
        if want("10"):
            load_clip(b, "timeline", "B11_step10_load", env=("DURATION=40s",))
            r = sh("docker compose exec -T redis redis-cli --scan --pattern 'tl:*' | head -5", check=False, capture=True)
            keys = [k for k in (r.stdout or "").split() if k]
            txt = "127.0.0.1:6379> KEYS tl:*\n" + "\n".join(f'{i+1}) "{k}"' for i, k in enumerate(keys[:5])) + "\n"
            if keys:
                r2 = sh(f"docker compose exec -T redis redis-cli LRANGE {keys[0]} 0 9", check=False, capture=True)
                txt += f"127.0.0.1:6379> LRANGE {keys[0]} 0 9\n" + "\n".join(f'{i+1}) "{v}"' for i, v in enumerate((r2.stdout or '').split())) + "\n"
            d = OUT / "B11_step10_redis"; d.mkdir(exist_ok=True); (d / "redis.txt").write_text(txt)

            def outage():
                time.sleep(20); sh("docker compose stop redis", check=False)
                (OUT / "B12_step11_before" / "events.txt").write_text(f"redis_down {time.time()}\n")
                time.sleep(20); sh("docker compose start redis", check=False)
            load_clip(b, "mixed", "B12_step11_before", env=("DURATION=60s",), during=outage)
        # ---------- STEP 11 ----------
        set_step(11)
        if want("11"):
            def outage2():
                time.sleep(20); sh("docker compose stop redis", check=False)
                time.sleep(20); sh("docker compose start redis", check=False)
            load_clip(b, "mixed", "B12_step11_after", env=("DURATION=60s",), during=outage2)
        b.close()
    log("ALL DONE")


if __name__ == "__main__":
    main()
