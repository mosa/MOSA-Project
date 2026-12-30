// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.Net.Sockets;
using System.Text.Json;

namespace Mosa.Utility.Lab;

// The client library (spec 21): the same surface as Lab, over
// a TCP connection to a lab running anywhere - the Launcher
// UI, an AI client, a bench user on another machine. It owns
// the connection, the greeting, its selection state, feedback
// routing, and the async run handles; callers never see the
// wire. The exe's interactive connect mode is built on the
// same protocol (as a dumb pipe, for humans).
public sealed class LabClient : LabClientBase
{
	private readonly TcpClient client;

	public LabClient(string host = "localhost", int port = 4100)
		: this(Connect(host, port))
	{
	}

	private LabClient(TcpClient client)
		: base(client.GetStream())
	{
		this.client = client;
	}

	private static TcpClient Connect(string host, int port)
	{
		var client = new TcpClient();
		client.Connect(host, port);
		return client;
	}

	protected override void Dispose(bool disposing)
	{
		base.Dispose(disposing);

		if (disposing)
			client.Dispose();
	}

	// The wire upload (protocol 4.1): the local source is
	// assembled into blocks in the lab's expected order -
	// manifest first, then the artifact, then payload - and
	// streamed after the lab's # ready. With gzip, each
	// block's payload is compressed first (compression is a
	// property of the upload, announced in the command).
	public override void UploadImage(string device, string imagePath, string manifestPath = null, bool gzip = false)
	{
		var sourceIsFolder = Directory.Exists(imagePath);
		var sourceFolder = sourceIsFolder ? imagePath : Path.GetDirectoryName(Path.GetFullPath(imagePath));
		var manifestFile = manifestPath ?? (sourceIsFolder
			? Path.Combine(imagePath, "manifest.json")
			: Path.Combine(sourceFolder, "manifest.json"));

		using var document = JsonDocument.Parse(File.ReadAllText(manifestFile));
		var root = document.RootElement;
		var form = root.TryGetProperty("form", out var formValue) ? formValue.GetString() : "image";
		var artifact = root.TryGetProperty("artifact", out var artifactValue) ? artifactValue.GetString() : null;

		var temps = new List<string>();

		string Prepared(string path)
		{
			if (!gzip)
				return path;

			var temp = Path.Combine(Path.GetTempPath(), "mosa-lab-gzip-" + Guid.NewGuid().ToString("N"));
			temps.Add(temp);

			using (var input = File.OpenRead(path))
			using (var output = File.Create(temp))
			using (var compressor = new System.IO.Compression.GZipStream(output, System.IO.Compression.CompressionLevel.Fastest))
				input.CopyTo(compressor);

			return temp;
		}

		try
		{
			var blocks = new List<UploadBlock>
			{
				new UploadBlock("manifest", "manifest.json", Prepared(manifestFile)),
			};

			if (form == "build")
			{
				foreach (var name in DeviceImage.BuildPayloadNames(manifestFile))
					blocks.Add(new UploadBlock("file", name, Prepared(Path.Combine(sourceFolder, name))));
			}
			else if (form == "loose")
			{
				if (!sourceIsFolder)
					throw new LabException("bad-value", "A loose set uploads from its folder (the kernel and files/ travel as blocks).");

				blocks.Add(new UploadBlock("file", artifact, Prepared(Path.Combine(imagePath, artifact))));

				foreach (var entry in root.GetProperty("files").EnumerateArray())
				{
					var relative = entry.GetProperty("path").GetString();
					blocks.Add(new UploadBlock("file", Path.Combine("files", relative), Prepared(Path.Combine(imagePath, "files", relative))));
				}
			}
			else
			{
				var artifactPath = sourceIsFolder ? Path.Combine(imagePath, artifact) : imagePath;
				blocks.Add(new UploadBlock("image", artifact ?? Path.GetFileName(imagePath), Prepared(artifactPath)));
			}

			var lines = UploadViaTransport($"file device={Channel.Quote(device)} image=@upload{(gzip ? "-gzip" : "")}", blocks);
			EnsureOk(lines);
		}
		finally
		{
			foreach (var temp in temps)
				File.Delete(temp);
		}
	}
}
