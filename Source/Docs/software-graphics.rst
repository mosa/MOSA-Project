Software graphics architecture
==============================

Status and scope
----------------

MOSA's existing software graphics live in ``Mosa.Windows``.  This document
describes the software graphics components and their current limitations.
CoolWorld has been retired; Nova is the supported desktop integration target.
The reference image is ``Mosa.BareMetal.Nova/Assets/Designer.png``.

Existing components
-------------------

``Surface`` owns a managed, strided, premultiplied-ARGB buffer.  It clips
fills and composites, and supports overlapping copies.  ``Canvas`` fills
clipped paths using coverage antialiasing; ``Path`` provides polygons and
fixed-step Bezier curves.  ``Backgrounds`` provides simple linear and radial
fills.  ``BitmapText`` and ``GlyphCache`` use fixed-size monochrome glyphs;
``Mosa.DeviceSystem.Fonts`` also provides simple bitmap fonts.  These are not
proportional antialiased fonts.  ``Color32`` provides premultiplication,
source-over, opacity, interpolation, additive and modulation operations.
``LinearGradient`` provides strictly ordered, premultiplied multi-stop colors,
16.16-position sampling and clipped source-over rectangular fills along
arbitrary directions; its optional ordered dithering reduces quantization
banding.  Horizontal fills cache column samples, including the four repeating
ordered-dither rows, to avoid resampling every screen pixel.
``RadialGradient`` uses the same stops for ellipses.  ``Canvas``
can also fill paths with linear or radial gradients in surface coordinates;
linear path fills support the same optional ordered dithering.  Raster bands
end at the next edge endpoint or intersection.  Intersection checks pair only
edges active at the band start: no other edge can intersect before that next
endpoint.  This avoids a full path-edge pair scan for every band of the 28
wallpaper glow layers, while preserving fixed-point coverage, fill rules and
dithering.  The active-edge index buffer is owned by each canvas and reused
without per-fill allocation, including disjoint parallel wallpaper bands.  An
opt-in adaptive cubic path operation accepts a tolerance in path units; callers
must account for subsequent canvas scaling.  ``Blur.Box`` performs a separable,
bounded box blur on a caller-selected in-bounds region; repeated passes
approximate a Gaussian.  ``Blur.Gaussian`` applies a truncated, fixed-point
Gaussian kernel in two passes with a maximum radius of 128 pixels; it uses an
approximate exponential and region-edge extension.  ``Lighting.Radial`` draws a bounded elliptical
highlight using source-over or clamped additive compositing.
``Lighting.DropShadow`` blurs a selected alpha-mask rectangle with transparent
padding and composites the result using a caller-supplied premultiplied color.
``Lighting.EdgeGlow`` uses the same bounded blur while suppressing the glow
inside the original mask.

``RasterFont`` provides immutable grayscale glyph masks, Unicode scalar
lookup with a required fallback, baseline metrics, kerning, letter spacing,
measurement and clipped premultiplied text drawing.  One instance represents
one raster size and weight; it does not scale masks or parse font files.
The bundled Inter wallpaper glyph subset uses sizes 18, 32, 56, 96 and 160 with regular
and bold weights.  Its SIL license is in ``Mosa.Windows/InterWallpaperFont.OFL.txt``.
A separate 43-pixel Inter subset supplies the architecture label (32 points at
96 DPI); its license is in ``Mosa.Windows/InterArchitectureFont.OFL.txt``.
The wallpaper welcome subtitle uses regular and bold Inter subsets at sizes
6, 8, 12, 18, 32, 56 and 96, with its license in
``Mosa.Windows/InterSubtitleFont.OFL.txt``.
The ``MOSA Code`` subset is derived from Microsoft's Cascadia Code variable
font.  It includes printable ASCII at 14 and 16 pixels in regular and bold
weights.  Its family name avoids Cascadia Code's reserved font name; the SIL
license is in ``Mosa.Windows/MosaCodeFont.OFL.txt``.  Source:
https://github.com/microsoft/cascadia-code.

The Nova desktop owns its compositor background surface and presents it
through ``IDisplay``.  The Multiboot implementation honors framebuffer pitch
and channel layout; the device implementation uses the device's framebuffer
addressing and update interface.  The VMware driver supplies a pitched
addressing function, while VirtIO uses its own device buffer.  The graphics
engine must not take ownership of either device's memory or bypass their
presentation protocols.  The compositor repaints windows and the cursor over
its cached background, and recreates the desktop after a mode change.
``MousePointer`` provides a transparent, antialiased arrow with a white fill,
dark outline and a top-left hotspot; Nova caches it on the cursor layer.

``Mosa.Windows`` is compiled against Korlib through ``Mosa.BareMetal.targets``.
Host .NET APIs cannot be assumed to work in native code merely because they
exist in TinyCoreLib or in a desktop .NET installation.  Host tests link the
same source into ``Mosa.Kernel.BareMetal.xUnit``; native validation must also
compile and execute the relevant paths with MOSA.

Extension design
----------------

* Core: extend ``Surface``, ``Canvas``, ``Path`` and related graphics types;
  retain premultiplied ARGB throughout and account for stride and clipping.
  Add reusable gradient paints, adaptive path flattening and bounded effects
  rather than embedding those algorithms in wallpaper code.  Preserve existing
  solid-paint and compositor behavior.
* Fonts: use a host-only converter to produce licensed glyph masks and
  explicit metrics/kerning tables.  Native code consumes those tables without
  a runtime TrueType parser.  Keep resource sizes, font license notices, glyph
  fallback and supported scripts explicit.  Separate font conversion from the
  bare-metal dependency graph.
* Wallpaper: use the core and font APIs with normalized layout and
  aspect-preserving branding.  Nova presents its desktop over a temporary
  gradient, then renders the procedural wallpaper on a worker-owned surface.
  On initial startup the worker pauses after the base gradient, each lighting
  operation and each of the first three waves so the compositor can safely
  present intermediate stages.  All
  parallel bands have joined before each handoff; the worker resumes only
  after the compositor releases the surface.  On resize the existing image is
  stretched to the new size until a completed replacement is ready; stale
  results are discarded and the latest requested size is regenerated.
  A status window
  shows the percentage of completed preparation and rendering stages, not an
  estimate of elapsed or remaining time.  The worker allocates its own surface
  and uses scheduler workers to render disjoint wave bands; each layer is
  completed before the next begins.  Threads Monitor starts in the upper-right,
  Memory Monitor in the lower-left and CPU Performance Monitor in the lower-right;
  the main terminal starts minimized.  The graphical taskbar CPU
  meter uses native-size, anti-aliased 14-pixel Inter percentage glyphs with a
  contrast shadow, rather than enlarged bitmap digits.  Its licensed numeric
  subset is generated by the same host font converter; no font parser is
  needed at runtime.  The separate wallpaper-only
  demonstration renders synchronously.  Preserve the optional bitmap wallpaper
  unless an explicit option selects the generated one.
* Preview: use the same software-rendering source on the host and isolate file
  encoding in a host-only tool.  Compare output at the requested sizes with an
  actual supplied reference; do not substitute a bitmap for native drawing.

Generating fonts and previews
-----------------------------

The host-only converter requires Python and the dependencies in
``Diagnostics/FontConverter/requirements.txt``.  Supply a licensed font,
its license and an explicit character subset; the tool emits a C# factory,
separate binary subsets and a copy of the license.  It refuses to overwrite
existing files.  For example::

   python Diagnostics/FontConverter/convert.py --font Inter.ttf --license OFL.txt --output InterFont.cs --binary-output FontData --license-output InterFont.OFL.txt --family Inter --class-name InterFont --sizes 18,32,56,96,160 --weights Regular,Bold --characters "? MOSAProjectOPERATINGYS"

The bundled subset was generated from the Google Fonts Inter variable font;
its source is https://github.com/google/fonts/tree/main/ofl/inter.  Inter is
licensed under the SIL Open Font License 1.1; the font license and copyright
notice accompany the generated glyph data.  Only use fonts whose open-source
licenses permit the intended conversion and redistribution.  Kerning is
measured for each requested glyph pair.  Unlisted characters use ``?``.
The build converts each binary subset to managed static data in its intermediate
directory; at runtime the selected subset is copied and decoded without a font
parser or direct access to native memory.  The same data is used by host previews.

The background uses a saturated navy-to-violet horizontal base with localized
additive blue illumination above center-right, blue at the left wave origin,
and violet near the right edge.  Dark central negative space and lower blue
illumination follow sampled reference colors rather than a broad pale glow.
The glowing wave paths run continuously from the left edge to the right edge.
The cyan and blue paths share the central crossing; a lower purple sweep rises
to the right while the accent converges into the main upper-right boundary.
Translucent strokes and localized crossing illumination preserve their layering.

The branding uses filled diamond top faces with background-visible gaps;
face height, stacking pitch and gap width follow the reference proportions.
The subtitle and both decorative lines sit directly beneath the title text,
not the diamonds; the row spans the title's left and right edges.  The title's
original top margin is halved using its glyph bearing, and the diamonds,
subtitle and decorative lines move upward by the same amount so their relative
spacing is preserved.

The preview links the same graphics source as the native renderer; PNG
encoding is host-only.  Generate the three standard resolutions with::

   dotnet run --project Source/Mosa.Tool.WallpaperPreview -- <output-directory>

Or append a width and height to render a single size.  Compare the results
against the Nova reference before treating the procedural image as a visual
replacement.  High-resolution performance and native display integration
still require validation on the target hardware.

Wallpaper regression validation
------------------------------

Run the linked-source host wallpaper, coverage and gradient tests with::

   dotnet test Source/Mosa.Kernel.BareMetal.xUnit --filter "FullyQualifiedName~WindowsWallpaperTests|FullyQualifiedName~WindowsCanvasTests|FullyQualifiedName~WindowsLinearGradientTests"

The desktop regression checks the unchanged 640-by-480 native sample
(``4281087389`` at ``(320, 365)``), opacity and every visible pixel against a
parallel render with padded stride.  Coverage golden tests include fractional
self-intersections with inactive contours and both fill rules.

Host timings do not replace native execution.  From the repository root,
validate the original x86 unoptimized desktop test using the existing CLI::

   dotnet build Source/Mosa.Utility.UnitTests/Mosa.Utility.UnitTests.csproj
   dotnet build Source/Mosa.UnitTests.BareMetal.x86/Mosa.UnitTests.BareMetal.x86.csproj
   dotnet bin/Mosa.Utility.UnitTests.dll -filter WindowsWallpaperTests.RenderDesktopSize -o0 -check

Keep the native watchdog, test inputs and expected pixel unchanged.  A timeout
must be fixed in rendering, not hidden by extending the runner timeout.
