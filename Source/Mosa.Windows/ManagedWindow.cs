// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Mosa.Windows.Graphics;
using GraphicsPath = Mosa.Windows.Graphics.Path;

namespace Mosa.Windows;

/// <summary>A client and its separately rendered title bar, managed as one window.</summary>
/// <remarks>Draw into their surfaces, but use the owning manager for geometry, visibility and stacking.</remarks>
public sealed class ManagedWindow
{
	internal WindowManager Owner { get; }
	internal Window Shadow { get; }
	internal Rectangle RestoreBounds { get; set; }
	internal bool Closed { get; set; }
	public Window TitleBar { get; }
	public Window Client { get; }
	public bool IsMaximized { get; internal set; }
	internal Canvas TitleCanvas { get; set; }
	internal GraphicsPath TitlePath { get; }

	internal ManagedWindow(WindowManager owner, Window titleBar, Window client, Window shadow)
	{
		Owner = owner;
		TitleBar = titleBar;
		Client = client;
		Shadow = shadow;
		TitleCanvas = new Canvas(titleBar.Client, 64);
		TitlePath = new GraphicsPath(64);
	}
}
