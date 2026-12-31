// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Pipeline.Image;

/// <summary>
/// The Image Builder's parameters; the fields mirror the stage's
/// command line options (pipeline specification §8.7).
/// </summary>
public sealed class ImageBuilderOptions
{
	/// <summary>
	/// -platform — required when the input is only the kernel file;
	/// ignored when the input is a package (the package's platform is used).
	/// </summary>
	public string Platform { get; set; }

	/// <summary>
	/// -specification — the image and filesystem specification file.
	/// </summary>
	public string SpecificationFile { get; set; }

	/// <summary>
	/// -o / -output — the output file (the tool's concern).
	/// </summary>
	public string OutputFile { get; set; }
}
