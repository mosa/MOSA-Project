Font converter
==============

``convert.py`` is a host-only tool for generating raster-font assets used by
MOSA's software renderer. It requires Python and the packages listed in
``requirements.txt``. Supply a licensed font, its license, and an explicit
character subset. The tool emits a C# factory, separate binary subsets, and a
copy of the license; it refuses to overwrite existing files.

Example::

   python Diagnostics/FontConverter/convert.py --font Inter.ttf --license OFL.txt --output InterFont.cs --binary-output FontData --license-output InterFont.OFL.txt --family Inter --class-name InterFont --sizes 18,32,56,96,160 --weights Regular,Bold --characters "? MOSAProjectOPERATINGYS"

The bundled subset was generated from the Google Fonts Inter variable font:
https://github.com/google/fonts/tree/main/ofl/inter. Inter is licensed under
the SIL Open Font License 1.1; the font license and copyright notice accompany
the generated glyph data. Only use fonts whose open-source licenses permit the
intended conversion and redistribution. Kerning is measured for each requested
glyph pair; unlisted characters use ``?``.

The build converts each binary subset to managed static data in its
intermediate directory. At runtime the selected subset is copied and decoded
without a font parser or direct access to native memory. Host previews use the
same data.
