# Demo film

The `demo/` directory makes the 66-second launch film `demo/out/codeeditor-launch.mp4` from live [Playground](playground.md) recordings. See `demo/README.md` for the commands and [verification](verification.md) for the source of the numbers.

```mermaid
flowchart LR
    Director[Director.cs] --> Playground --> Takes[Takes and marks]
    Takes --> Film[film.js timeline]
    Cues[cues.json] --> Audio[build.mjs]
    Film --> Render[render.mjs]
    Audio --> Render --> MP4
```

## Store trailer

`npm run store` makes the 48-second Microsoft Store trailer `demo/out/codeeditor-store-trailer.mp4` and `StoreAssets/trailer-thumbnail.png`. The trailer uses the same recordings and the same `film.js`. `index.html?cut=store` selects it.

- `PLACE` gives the trailer time of each launch block. The trailer omits all other launch blocks. `block(..., true)` makes a block for the trailer only.
- The trailer shows the app name first and last. It does not name NuGet or the Microsoft Store.
- The publisher name in the trailer is `XAKPC Dev Labs`. Do not add a personal name.
- Partner Center requires MP4 or MOV, 1920x1080, a 1920x1080 PNG thumbnail and no age ratings. It recommends 60 seconds or less. The Store can crop the top and the bottom, so keep important text away from these edges.
- The Store shows the trailer at the top of the page only if the listing has the 16:9 super hero art. See [store-assets](store-assets.md).
- The last encode uses the Partner Center settings: H.264 High, 2 B-frames, closed GOP of 30 frames, 50 Mbps and 384 kbps AAC.
- `audio/cues-store.json` contains the sound cues of the trailer.

## Contracts

- `director.targets` adds `Director.cs` to the Playground through `CustomAfterMicrosoftCommonTargets`. The normal project contains no demo code.
- `record.ps1` sets `RepositoryRoot` to `demo/work/`. This keeps demo `bin` and `obj` files away from the normal outputs.
- The director runs only with `--direct`. It uses `UnsafeAccessor` for `_focused`, `ResetBlink`, `_pendingHoverPos`, `OnHoverTick` and `Vertical`. A rename of these members breaks the demo build or run.
- `gfxcapture` waits for a new frame. The director repaints the page when it stops a take, or ffmpeg does not read the quit key.
- The `blood` scene is not in the film. `record.ps1 -Scenes blood` records it. The scene selects Blood in the Workbench language list and shows the [splat](playground.md#blood-sample). ffmpeg adds the zoom, and the result is `demo/out/blood-syntax.mp4`.
- `gfxcapture` records one window. A WinUI drop-down list opens in a different window. Set `ShouldConstrainToRootBounds` on its `Popup` before the list opens. The `blood` scene draws its own pointer and does not move the mouse.
- The `find` scene shows the count from the find bar in large text. If you change the sample text in `FindText`, update the total in `film.js`. The director uses `en-US` number formats.
- The `home` take shows the Playground app: Home, the Decorations page, the source code panel and an option that changes the code.
- The language scene shows all built-in languages. Blood is the last one and stays longer, so that the splat is visible.
- The end card names NuGet, the Microsoft Store and the GitHub repository. Publish the film only when all three are public.
- `film.js` places each scene with `block(from, to, rate, build)`. Update `cues.json` and the times in `audio/build.mjs` when a scene moves.
- The last frames continue into the first frame. Keep this loop when the opening changes.

```js
block(32, 27, 8 / 7, () => { /* scene time 32 starts at film second 27 */ });
```

The film starts with a hook and proof. It then shows context, features and more advanced examples. The one-line XAML setup is the payoff. The Playground tour and the numbers follow it. The end card leads back to the start.

`demo/work/`, `demo/out/`, `demo/tools/` and `node_modules/` are not in Git.
