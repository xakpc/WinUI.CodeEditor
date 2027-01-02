# Demo film

Builds two films from live recordings of the Playground: the 66-second launch film and the 48-second Microsoft Store trailer.

```powershell
cd demo
npm install
pwsh -File record.ps1                  # build a Native AOT Playground and record every scene
pwsh -File record.ps1 -SkipBuild -Scenes ide,find
pwsh -File record.ps1 -Scenes blood    # optional take: pick Blood in the language list
npm run audio                          # synthesize work/music.wav
node video/render.mjs --stills 5,25    # check frames in work/stills
npm run render                         # write out/codeeditor-launch.mp4
npm run store                          # write out/codeeditor-store-trailer.mp4 and StoreAssets/trailer-thumbnail.png
```

Put an `ffmpeg.exe` with the `gfxcapture` filter (tested with 9.1) in `tools/`. The encoder is `h264_amf` and needs an AMD GPU. Change it in `director/Director.cs` and `video/render.mjs` for other hardware. Keep the Playground window visible while it records.

The numbers on screen come from `scripts/test-playground.ps1` and `dotnet test tests -c Release`. Update `video/film.js` when they change.
