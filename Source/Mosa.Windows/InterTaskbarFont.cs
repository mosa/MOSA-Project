// Copyright (c) MOSA Project. Licensed under the New BSD License.
// Glyph data is derived from licensed font software; see the accompanying license.
using System;
using Mosa.Windows.Graphics;

namespace Mosa.Windows;

public static class InterTaskbarFont
{
	public static RasterFont Create(int size, int weight)
	{
		if (size == 14 && weight == 400) return Create14Weight400();
		throw new ArgumentOutOfRangeException();
	}

	private static RasterFont Create14Weight400()
	{
		return new RasterFont("Inter", 14, 400, 14, 4, 0, new RasterGlyph[]
			{
				new RasterGlyph(37, 14, 12, 0, 11, 14, Convert.FromBase64String("AAAXUCIAAAAADikAAAAAGN+X4CwAAAC0cwAAAABdsQCMgAAAZcECAAAAAF2xAI9/ACHlIAAAAAAAFt6i4ikCwmMAAAAAAAAAE0gcAHWyAAAAAAAAAAAAAAAs5BcAVGsVAAAAAAAABc5TAHjCjNMBAAAAAACFowAAxkcA6yIAAAAAN98QAAC7VAb0FgAAAArYRAAAAEzl0J8AAAAAAAAAAAAAABYnAAAA")),
				new RasterGlyph(45, 6, 5, 0, 5, 6, Convert.FromBase64String("A+zs7OxqADg4ODgZAAAAAAAAAAAAAAAAAAAAAAAA")),
				new RasterGlyph(48, 9, 12, 0, 11, 9, Convert.FromBase64String("AAAAKkkfAAAAAAOl+Nv5gAAAAHLlIAA8+EcAANlvAAAAn6wAEP8wAAAAX+MAJP8ZAAAARvgAIv8cAAAASfUAC/04AAAAZ9wAAM2BAAAAsKAAAFr0SAtp+zIAAAB59f/sWgAAAAAABRoCAAAA")),
				new RasterGlyph(49, 6, 11, 0, 11, 6, Convert.FromBase64String("AAAMMBYAADLb/3gAO/V70ngAPzsA0HgAAAAA0HgAAAAA0HgAAAAA0HgAAAAA0HgAAAAA0HgAAAAA0HgAAAAA0HgA")),
				new RasterGlyph(50, 9, 11, 0, 11, 9, Convert.FromBase64String("AAACOEoYAAAAABnQ9uH6bQAAAKjDCgBN/icAAJ5JAAAA7FUAAAAAAAAm/yoAAAAAAAfFqQAAAAAAAqjTDgAAAAAAluAbAAAAAACD5yQAAAAAAG/5USQkJBMAAPP//////4wA")),
				new RasterGlyph(51, 9, 12, 0, 11, 9, Convert.FromBase64String("AAABNUwhAAAAAB7S9t79jAAAALW3DAA6/j0AAFUiAAAA5WYAAAAAAABF/CwAAAAAg9rxTgAAAAAAOWqz4iUAAAAAAAAAq6YADZQiAAAAiMMAAdK/KQ1R73IAACC7/v/xggEAAAAADh0FAAAA")),
				new RasterGlyph(52, 9, 11, 0, 11, 9, Convert.FromBase64String("AAAAAAA3LAAAAAAAACz/7AAAAAAAAcb/4wAAAAAAatVm3AAAAAAa7ztg3AAAAACtmABg3AAAAE3mDwBg3AAAC+KIODiY/zgNKOzs7Oz//+w3AAAAAABk3AAAAAAAAABk3AAA")),
				new RasterGlyph(53, 8, 12, 0, 11, 8, Convert.FromBase64String("ABEwMDAwMAAAcfz09PT0AACQqgAAAAAAAK+LAAAAAAAAzo+Jol0AAADZ3o2P8p8AAAAAAAA8/jQAAAAAAADWaQuUJAAABOtcANG6IBGg6g8AJMf//9MzAAAAABQXAAAA")),
				new RasterGlyph(54, 9, 12, 0, 11, 9, Convert.FromBase64String("AAAAIkwtAAAAAACM+975sgcAAFzpKwAf5XkAAMluAAAAN0QACP0vZJ2BGQAAIv+/wILK6R8AKP+pAAAIypwAFv9NAAAAcc4AAOBqAAAAk7sAAHDwQQhg/FcAAAKH9f/wdAAAAAAAAhsFAAAA")),
				new RasterGlyph(55, 8, 11, 0, 11, 8, Convert.FromBase64String("DzAwMDAwMAxQ9PT09PX/QAAAAAAAWPESAAAAAALWggAAAAAAWvARAAAAAALYgAAAAAAAXO8QAAAAAAPZfgAAAAAAXu4PAAAAAAPbfAAAAAAAYO4OAAAAAA==")),
				new RasterGlyph(56, 9, 12, 0, 11, 9, Convert.FromBase64String("AAABNkweAAAAABbN9tz8iQAAAJvPDgA7/j4AAMKIAAAA4WYAAIHSEABA+ykAAASu9tz6XgAAAG7yfVyn7SUADvhLAAAAqq4AIv8pAAAAhskAAta5JAlJ7H4AACK+/v/zjAMAAAAADh0GAAAA")),
				new RasterGlyph(57, 9, 12, 0, 11, 9, Convert.FromBase64String("AAACOUUTAAAAACLW8tv5cgAAAMTEDQBO+jkAGP81AAAAqJkAH/8rAAAAoscAAdykAQAv9dQAADzw07vqoskAAAAWZGQXhaYAA5UvAAAB02IAALPKJRST4QkAABW3///QKgAAAAAAERgAAAAA")),
				new RasterGlyph(63, 7, 12, 0, 11, 7, Convert.FromBase64String("AAAlTCsAAACU+dL3owE//zgAJflJJ1cAAADYawAAAABT/jMAAAB592oAAAAv/UEAAAAAVdgAAAAAAAAAAAAAAABPpQcAAAAAifQVAAAAAAEKAAAA")),
			}, new KerningPair[]
			{
				new KerningPair(55, 52, -1),
			}, 63);
	}
}
