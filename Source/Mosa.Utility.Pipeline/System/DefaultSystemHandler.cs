// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Text;

namespace Mosa.Utility.Pipeline.System;

/// <summary>
/// The System Builder's default handler. In the first build its action
/// is the temporary pseudo action of T2: it adds TEST.TXT at the root,
/// containing exactly the text "This is a test file.".
/// </summary>
public sealed class DefaultSystemHandler : ContainerHandler
{
	public const string TestFileName = "TEST.TXT";
	public const string TestFileContent = "This is a test file.";

	public override void Apply(VirtualContainer container)
	{
		container.Add(VirtualFile.FromBytes(TestFileName, Encoding.UTF8.GetBytes(TestFileContent)));
		container.Add(new FileCommand(TestFileName));
	}
}
