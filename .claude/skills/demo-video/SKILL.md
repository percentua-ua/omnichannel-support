---
name: demo-video
description: Record, caption, cut and splice scenes into the SupportHub demo videos (docs/media/omnichannelsupport-demo.mp4, evals-demo.mp4) on Windows with headless Edge and ffmpeg. Use when asked to record a screen/page/dashboard for the demo, add or replace a scene, add captions, trim or re-order the video, or regenerate its poster image.
---

# Demo video: record, caption, splice

Tools: **ffmpeg/ffprobe** (installed via winget, on PATH) and **headless Edge** for pixel-exact page captures.
Work in the session scratchpad; copy only the final MP4 into `docs/media/`. Back up the original first.

## 1. Match the existing video

Probe before you render anything. New clips must match the existing video's size, frame rate and codec, or the concat breaks or looks wrong:

```bash
ffprobe -v error -show_entries stream=codec_name,width,height,r_frame_rate,pix_fmt:format=duration -of compact docs/media/omnichannelsupport-demo.mp4
```

Last known: `omnichannelsupport-demo.mp4` is 1080x856, 15 fps, H.264 High, yuv420p, no audio, about 3.5 min.
`evals-demo.mp4` is 1920x1080, 15 fps. Grafana is shown in its **dark** theme.

Both videos have the same frame: an **opening title card** (below), the scenes with captions, then a closing card
(the demo's has bullet points and fades in over about 0.75 s). The README poster PNGs are separate images (title,
text, orange "Watch the demo" button). The opening card repeats the poster's title and text.

### Opening title card (same style as the eval video)

5.5 s on navy `#1B2230`: a fade in of about 0.3 s from black, then a 0.5 s fade out. Three centred lines in Segoe UI:
the title (bold, white), a subtitle (`#C3C9D6`) and a description (smaller, `#8A93A6`). Sizes at 1080 px wide are
46 / 24 / 17 px, centred at y = 342 / 433 / 480 of 856. At 1920x1080, multiply by 1.78 and centre at
y = 432 / 547 / 622.

```bash
ffmpeg -y -f lavfi -i "color=c=0x1B2230:s=1080x856:r=15:d=5.5" -vf "\
drawtext=textfile=t1.txt:fontfile='C\:/Windows/Fonts/segoeuib.ttf':fontsize=46:fontcolor=white:x=(w-text_w)/2:y=342-text_h/2,\
drawtext=textfile=t2.txt:fontfile='C\:/Windows/Fonts/segoeui.ttf':fontsize=24:fontcolor=0xC3C9D6:x=(w-text_w)/2:y=433-text_h/2,\
drawtext=textfile=t3.txt:fontfile='C\:/Windows/Fonts/segoeui.ttf':fontsize=17:fontcolor=0x8A93A6:x=(w-text_w)/2:y=480-text_h/2,\
fade=in:0:4,fade=out:st=5:d=0.5,format=yuv420p" -c:v libx264 -crf 20 card.mp4
```

## 2. Find where a scene goes

- Contact sheet (one tile every 6 s): `ffmpeg -i in.mp4 -vf "fps=1/6,scale=360:-1,tile=6x6" -frames:v 1 sheet.png`
- Exact cut: print brightness per frame and look for the jump. `scene` detection misses dark-to-dark cuts.
  `ffmpeg -ss 184 -t 8 -i in.mp4 -vf "fps=4,signalstats,metadata=print:key=lavfi.signalstats.YAVG" -f null - 2>&1 | grep -o "pts_time:[0-9.]*\|YAVG=[0-9.]*" | paste - -`
- Insert new scenes **before** the closing title card.

## 3. Capture a page

| Need | Approach |
|---|---|
| Static page or dashboard, possibly a scroll | **Headless Edge full-page screenshot** at the video width, then animate a crop in ffmpeg (below). Sharp, repeatable, and no desktop is recorded. |
| Real clicks, typing, hovers | Record with a browser automation tool (Playwright `recordVideo` at the video size). Not installed in this repo; ask before adding it. |
| Anything else | Don't record the desktop (`gdigrab`): it captures whatever else is on screen. |

The in-app browser pane caps screenshots at 800 px wide, which is too small for a 1080 px video. Use it only to check the page.

### Pages that need the user's sign-in (GitHub PRs and Actions runs)

Logged-out GitHub pages show "Sign in / Sign up" banners and hide job logs and summaries. Never ask for or copy the user's cookies. Instead:

1. Start Edge with a **scratch profile** and a **local DevTools port**, and let the user sign in themselves:
   `Start-Process msedge -ArgumentList "--user-data-dir=`"$S\edge-gh-signed`"","--no-first-run","--remote-debugging-port=9333","--remote-allow-origins=http://127.0.0.1:9333","<url>"`
2. Tell them to **leave the window open**. Headless Edge can't reuse the profile while it's open. Force-stopping Edge before it saves its cookies loses the sign-in, so they'd have to sign in again.
3. Capture with [cdp-shot.ps1](cdp-shot.ps1). It's PowerShell plus .NET WebSocket, because the installed Node is v14, which has no `fetch` or `WebSocket`. It sets a 1920xN viewport, navigates to each page, and prints `signedIn=True|False` from GitHub's `user-login` meta tag:
   `& .\cdp-shot.ps1 -OutDir $S\frames -Height 2400 -Jobs ([ordered]@{ run = 'https://github.com/<owner>/<repo>/actions/runs/<id>' })`
4. When you're done, stop only the Edge processes whose command line contains the scratch profile path, and **delete the profile folder**: it holds the user's session.

Good GitHub shots: the PR's "All checks have passed" box, the run page (job graph, plus the job summary the workflow writes with `$GITHUB_STEP_SUMMARY`), and a job's step list. Find run and job ids without signing in: `curl https://api.github.com/repos/<owner>/<repo>/actions/runs?per_page=10` and `.../runs/<id>/jobs`.

```powershell
$edge = "${env:ProgramFiles(x86)}\Microsoft\Edge\Application\msedge.exe"
& $edge --headless=new --disable-gpu --hide-scrollbars --force-device-scale-factor=1 --virtual-time-budget=15000 `
  --window-size=1080,2400 --user-data-dir="$S\edge-prof" "--screenshot=$S\dash.png" `
  "http://localhost:3000/d/supporthub-mongodb?from=now-30m&to=now&kiosk=tv"
```

- `--virtual-time-budget` gives the panels time to load their queries. Open the PNG and check that no panel is still blank or loading.
- Make the window taller than the page so the scroll can go past the last panel. That leaves room for the caption below the content.
- Grafana allows anonymous viewing locally, so no sign-in is needed. Pages behind sign-in don't render headless; ask the user.
- Only show invented demo data (the demo tenants). Never show real customer names, messages or IDs.

## 4. Turn the screenshot into a clip, with captions

Hold, eased scroll, hold. Captions use the same style as the rest of the video: white Segoe UI 26 px on a black 85 % box, centred, 62 px from the bottom, one short sentence per beat.

```bash
F="fontfile='C\:/Windows/Fonts/segoeui.ttf':fontcolor=white:fontsize=26:box=1:boxcolor=black@0.85:boxborderw=12:x=(w-text_w)/2:y=h-62"
ffmpeg -y -loop 1 -framerate 15 -t 13 -i dash.png -filter_complex \
 "[0]crop=1080:856:0:'if(lt(t,4),0,if(lt(t,6.5),700*(1-cos(PI*(t-4)/2.5))/2,700))',\
drawtext=textfile=cap1.txt:$F:enable='lt(t,4)',drawtext=textfile=cap2.txt:$F:enable='gte(t,6.5)',format=yuv420p" \
 -c:v libx264 -crf 20 -r 15 clip.mp4
```

- Put caption text in files (`textfile=`) to avoid escaping `:`, `'` and `%`. Escape the drive colon in `fontfile` as `C\:`.
- The eval video (1920x1080) uses **two-line** captions: Segoe UI 40 px, `line_spacing=6:text_align=C`, box black@0.65
  (which looks mid-grey over a white page), `boxborderw=18`, `y=h-44-text_h`. Its scenes are numbered "Step N · ...".
  The GitHub Actions part is Step 6, just before the Summary card, which starts at 162.0 s in the original.
- Give each caption at least 3–4 s. Check that a caption box doesn't cover an axis or a value the scene is about.

## 5. Splice and re-encode

```bash
ffmpeg -y -i orig.mp4 -i clip.mp4 -filter_complex \
 "[0:v]trim=0:190,setpts=PTS-STARTPTS[a];[0:v]trim=190,setpts=PTS-STARTPTS[c];[1:v]setpts=PTS-STARTPTS[b];[a][b][c]concat=n=3:v=1[v]" \
 -map "[v]" -c:v libx264 -profile:v high -pix_fmt yuv420p -crf 23 -r 15 -movflags +faststart new.mp4
```

Add the title card as one more input in front (`[t][a][b][c]concat=n=4`). Always rebuild from the **original**
backup, not from an earlier output: every re-encode loses quality.
Re-encode the whole video rather than using `-c copy`: a copy cut only lands on a keyframe. `crf 23` keeps the file about the same size (about 5 MB).
The video has no audio. If you ever add narration, add `-map 1:a` / `-c:a aac` and concat audio as well.

## 6. Check before you replace anything

- Tile frames around each splice point. ffmpeg 7 uses `-fps_mode passthrough`; it no longer accepts `-vsync`.
  `ffmpeg -i new.mp4 -vf "select='eq(n\,2820)+eq(n\,2895)+eq(n\,3015)',scale=540:-1,tile=3x1" -frames:v 1 -fps_mode passthrough check.png`
- Confirm the duration grew by the clip's length, and that the size and frame rate are unchanged (`ffprobe`).
- Then copy it to `docs/media/`. If the opening frame changed, update the poster PNG too:
  `ffmpeg -ss 2 -i new.mp4 -frames:v 1 -vf scale=1080:-1 docs/media/omnichannelsupport-demo.png`.
- If the demo now shows something new, update the README caption under the video.
- Tell the user what you checked by frames and what you didn't watch end to end.
