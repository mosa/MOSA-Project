// Copyright (c) MOSA Project. Licensed under the New BSD License.

namespace Mosa.Utility.Lab;

// The only protocol-aware layer. Parses one command line, executes
// it against the engine, and writes exactly one final response
// (OK/ERR) to the commanding session, preceded by any '#' reply
// data. Capabilities that are specced but not yet built answer
// ERR unsupported, never a parse failure (protocol 2.1).
public sealed partial class CommandDispatcher
{
	private readonly LabHost host;

	internal CommandDispatcher(LabHost host)
	{
		this.host = host;
	}

	private static readonly string[] DeferredCommands = { };

	public async Task ExecuteAsync(Session session, string line)
	{
		try
		{
			await ExecuteCoreAsync(session, line);
		}
		catch (LabException exception)
		{
			session.SendLine($"ERR {exception.Code} {exception.Message}");
		}
		catch (Exception exception)
		{
			session.SendLine($"ERR internal {exception.Message}");
		}
	}

	private async Task ExecuteCoreAsync(Session session, string line)
	{
		var tokens = Channel.SplitCommand(line);

		if (tokens.Count == 0)
			return;

		if (tokens.Skip(1).Contains("device=all") && tokens[0] is not ("power" or "on-disconnect" or "config"))
			throw new LabException("bad-value", "device=all is not supported by this command.");

		var pairs = new Dictionary<string, string>(StringComparer.Ordinal);
		var bare = new List<string>();

		switch (tokens[0])
		{
			case "version":
				session.SendLine($"OK tool=Mosa.Tool.Lab version={LabHost.ToolVersion} protocol=1");
				return;

			case "clock":
				if (tokens.Count != 1)
					throw new LabException("bad-command", "clock takes no arguments.");

				session.SendLine("OK local-time=" + DateTimeOffset.Now.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
				return;

			case "help":
				Help(session, tokens.Count > 1 ? tokens[1] : null);
				return;

			case "select":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				Select(session, pairs, bare);
				return;

			case "list":
				if (tokens.Count > 1 && tokens[1] == "power-switches")
				{
					Channel.ParsePairs(tokens, 2, pairs, bare);
					ListPowerSwitches(session, pairs, bare);
					return;
				}

				if (tokens.Count > 1 && tokens[1] == "runs")
				{
					Channel.ParsePairs(tokens, 2, pairs, bare);
					ListRuns(session, pairs);
					return;
				}

				Channel.ParsePairs(tokens, 2, pairs, bare);
				ListDevices(session, pairs);
				return;

			case "show":
				if (tokens.Count > 1 && tokens[1] == "power-switch")
				{
					Channel.ParsePairs(tokens, 2, pairs, bare);
					ShowPowerSwitch(session, pairs, bare);
					return;
				}

				if (tokens.Count > 1 && tokens[1] == "run")
				{
					Channel.ParsePairs(tokens, 2, pairs, bare);
					ShowRun(session, pairs);
					return;
				}

				if (tokens.Count > 1 && tokens[1] == "lab")
				{
					ShowLab(session);
					return;
				}

				Channel.ParsePairs(tokens, 1, pairs, bare);
				Show(session, pairs);
				return;

			case "register":
				if (tokens.Count > 1 && tokens[1] == "power-switch")
				{
					Channel.ParsePairs(tokens, 2, pairs, bare);
					RegisterPowerSwitch(session, pairs, bare);
					return;
				}

				Channel.ParsePairs(tokens, 1, pairs, bare);
				Register(session, pairs, bare);
				return;

			case "clone":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				Clone(session, pairs, bare);
				return;

			case "config":
				if (tokens.Count > 1 && tokens[1] == "power-switch")
				{
					Channel.ParsePairs(tokens, 2, pairs, bare);
					ConfigPowerSwitch(session, pairs, bare);
					return;
				}

				if (tokens.Count > 1 && tokens[1] == "lab")
				{
					Channel.ParsePairs(tokens, 2, pairs, bare);
					ConfigLab(session, pairs);
					return;
				}

				Channel.ParsePairs(tokens, 1, pairs, bare);
				Config(session, pairs);
				return;

			case "template":
				Channel.ParsePairs(tokens, 1, pairs, bare);

				if (bare.Count == 0 || pairs.Keys.Any(key => key != "device"))
					throw new LabException("bad-command", "template requires [device=<selector>] <name>[,<name>...].");

				pairs["template"] = string.Join(" ", bare);
				Config(session, pairs);
				return;

			case "boot-options":
				BootOptionsCommand(session, pairs, ParseVerbatimTail(tokens, pairs));
				return;

			case "file":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				await FileImageAsync(session, pairs);
				return;

			case "stage":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				await StageAsync(session, pairs);
				return;

			case "run":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				await RunCommandAsync(session, pairs);
				return;

			case "get":
				if (tokens.Count > 1 && tokens[1] == "image")
				{
					Channel.ParsePairs(tokens, 2, pairs, bare);
					GetImage(session, pairs);
					return;
				}

				throw new LabException("unknown-command", "get takes: get image.");

			case "package":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				PackageImage(session, pairs);
				return;

			case "abort":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				AbortCommand(session, pairs);
				return;

			case "power":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				await PowerCommandAsync(session, pairs, bare);
				return;

			case "activity":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				ActivityCommand(session, pairs, bare);
				return;

			case "on-disconnect":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				OnDisconnectCommand(session, pairs, bare);
				return;

			case "wake":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				await WakeCommandAsync(session, pairs);
				return;

			case "reboot":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				await GuestRebootAsync(session, pairs);
				return;

			case "reset":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				await ResetCommandAsync(session, pairs);
				return;

			case "follow":
			case "unfollow":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				FollowCommand(session, pairs, tokens[0] == "follow");
				return;

			case "serial":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				SerialCommand(session, pairs);
				return;

			case "send":
				SendCommand(session, pairs, ParseVerbatimTail(tokens, pairs));
				return;

			case "qmp":
				QmpCommand(session, pairs, ParseVerbatimTail(tokens, pairs));
				return;

			case "unregister":
				if (tokens.Count > 1 && tokens[1] == "power-switch")
				{
					Channel.ParsePairs(tokens, 2, pairs, bare);
					UnregisterPowerSwitch(session, pairs, bare);
					return;
				}

				Channel.ParsePairs(tokens, 1, pairs, bare);

				if (bare.Count > 0)
				{
					if (bare.Count != 1 || pairs.Count != 0)
						throw new LabException("bad-command", "unregister takes either [device=<selector>] or one category: all, virtual, qemu, physical.");

					UnregisterCategory(session, bare[0]);
					return;
				}

				DeviceCommand(session, tokens[0], pairs);
				return;

			case "enable":
			case "disable":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				DeviceCommand(session, tokens[0], pairs);
				return;

			case "status":
				Status(session);
				return;

			case "log":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				Log(session, pairs);
				return;

			case "prune":
				Channel.ParsePairs(tokens, 1, pairs, bare);
				Prune(session, bare.Contains("dry-run"));
				return;

			case "cleanup":
				if (tokens.Count != 1)
					throw new LabException("bad-command", "cleanup takes no arguments.");

				Cleanup(session);
				return;

			case "shutdown":
				Channel.ParsePairs(tokens, 1, pairs, bare);

				if (pairs.ContainsKey("device"))
				{
					await GuestShutdownAsync(session, pairs);
					return;
				}

				if (tokens.Count != 1)
					throw new LabException("bad-command", $"{tokens[0]} takes no arguments.");

				host.RequestProtocolShutdown(session);
				return;

			default:
				if (Array.IndexOf(DeferredCommands, tokens[0]) >= 0)
					throw Unsupported(tokens[0]);

				throw new LabException("unknown-command", $"Unknown command \"{tokens[0]}\". Try \"help\".");
		}
	}

	private static LabException Unsupported(string command) => new LabException("unsupported", $"The \"{command}\" command is not implemented in this build yet.");

	// The session's target: an explicit device= wins for this one
	// command; otherwise the session's selection; otherwise an
	// error (protocol 2.5).
	private Device RequireTarget(Session session, Dictionary<string, string> pairs)
	{
		if (pairs.TryGetValue("device", out var selector))
		{
			if (selector == "all")
				throw new LabException("bad-value", "device=all is supported only by power off and on-disconnect.");

			var device = host.Devices.Find(selector) ?? throw new LabException("unknown-device", $"No device matches \"{selector}\".");

			return device;
		}

		return session.Selected ?? throw new LabException("no-target", "No target: select a device or pass device=<selector>.");
	}

	// Every mutating command passes here; on an unowned device it claims ownership.
	private void RequireLease(Session session, Device device)
	{
		var claims = device.Owner != session;

		if (!device.TryAcquireLease(session, out var busyDetail))
			throw new LabException("device-busy", busyDetail);

		if (claims)
			SendLeaseGranted(session, device);
	}

	// All or nothing: a refused command claims none of its targets.
	private void RequireLeases(Session session, IReadOnlyList<Device> devices)
	{
		var claimed = new List<Device>();

		foreach (var device in devices)
		{
			var claims = device.Owner != session;

			if (!device.TryAcquireLease(session, out var busyDetail))
			{
				foreach (var taken in claimed)
					taken.ReleaseLease(session);

				throw new LabException("device-busy", busyDetail);
			}

			if (claims)
				claimed.Add(device);
		}

		foreach (var device in claimed)
			SendLeaseGranted(session, device);
	}

	private static void SendLeaseGranted(Session session, Device device)
	{
		session.SendLine($"* device={device.Name} lease=granted");
	}

	private void ActivityCommand(Session session, Dictionary<string, string> pairs, List<string> bare)
	{
		var device = RequireTarget(session, pairs);
		var clear = bare.Count == 1 && bare[0] == "clear";
		var hasStatus = pairs.TryGetValue("status", out var status);
		var hasDescription = pairs.TryGetValue("description", out var description);

		if (pairs.Keys.Any(key => key is not ("device" or "status" or "description"))
			|| (clear ? hasStatus || hasDescription : bare.Count > 0 || !hasStatus))
			throw new LabException("bad-command", "activity takes [device=<selector>] status=<word> [description=\"<text>\"], or [device=<selector>] clear.");

		if (!clear && !DeviceActivity.IsStatusWord(status))
			throw new LabException("bad-value", $"Bad activity status \"{status}\": one word of letters, digits, and '-'.");

		RequireLease(session, device);

		if (clear)
			host.ClearActivity(device);
		else
			host.SetActivity(device, new DeviceActivity(session, status, string.IsNullOrEmpty(description) ? null : description, DateTimeOffset.Now));

		session.SendLine($"OK device={device.Name} activity={(clear ? "none" : status)}");
	}

	private void Select(Session session, Dictionary<string, string> pairs, List<string> bare)
	{
		string selector = null;

		if (pairs.TryGetValue("device", out var byPair))
			selector = byPair;
		else if (bare.Count > 0)
			selector = bare[0];

		if (selector == null)
		{
			var current = session.Selected?.Name ?? "none";
			session.SendLine($"# selected={current}");
			session.SendLine($"OK selected={current}");
			return;
		}

		if (selector == "none")
		{
			session.Selected = null;
			session.SendLine("OK selected=none");
			return;
		}

		var device = host.Devices.Find(selector) ?? throw new LabException("unknown-device", $"No device matches \"{selector}\".");

		// A pointer only: selecting never claims (protocol 2.5).
		session.Selected = device;

		session.SendLine($"OK selected={selector}");
	}

	private void ListDevices(Session session, Dictionary<string, string> pairs)
	{
		var state = pairs.TryGetValue("state", out var value) ? value : "any";
		var count = 0;

		foreach (var device in host.Devices.Devices)
		{
			var deviceState = DeviceState(device);

			if (state != "any" && state != deviceState)
				continue;

			var image = device.TryLoadImage(out _);
			var power = device.PowerState;
			var powerFields = power.Stage != "off" && power.Since is { } since ? $" power-stage={power.Stage} power-since={since:O}" : "";
			var activity = device.Activity is { } current ? $" activity={current.Status}" : "";
			session.SendLine($"# device={device.Name} mac={device.Mac} kind={device.Config?.Kind ?? "unknown"} state={deviceState} image={image?.ArtifactName ?? "none"}{powerFields}{activity}");
			count++;
		}

		session.SendLine($"OK devices={count}");
	}

	private static string DeviceState(Device device)
	{
		if (device.Config != null && !device.Config.Enabled)
			return "disabled";

		if (device.ActiveRun != null)
			return "running";

		return device.IsLeased ? "leased" : "free";
	}

	private void Show(Session session, Dictionary<string, string> pairs)
	{
		var device = RequireTarget(session, pairs);

		if (device.Config == null)
			throw new LabException("bad-config", device.ConfigError ?? "The device has no usable configuration.");

		var keys = 0;

		foreach (var line in device.Config.ToText().Split('\n'))
		{
			if (line.Length == 0)
				continue;

			session.SendLine($"# device={device.Name} {line}");
			keys++;
		}

		session.SendLine($"# device={device.Name} on-disconnect={device.OnDisconnectPolicy}");
		keys++;

		var power = device.PowerState;

		if (power.Stage != "off" && power.Since is { } powerSince)
		{
			session.SendLine($"# device={device.Name} power-stage={power.Stage}");
			session.SendLine($"# device={device.Name} power-since={powerSince:O}");
			keys += 2;
		}

		if (device.OffInSeconds is { } seconds)
		{
			session.SendLine($"# device={device.Name} off-in={seconds}");
			keys++;
		}

		if (device.BootOptions != null)
		{
			session.SendLine($"# device={device.Name} options={device.BootOptions}");
			keys++;
		}

		if (device.Activity is { } activity)
		{
			session.SendLine($"# device={device.Name} activity={activity.Status}");
			keys++;

			if (activity.Description != null)
			{
				session.SendLine($"# device={device.Name} activity-description={DeviceActivity.QuoteText(activity.Description)}");
				keys++;
			}
		}

		if (device.Qemu?.GdbEndpoint != null)
		{
			session.SendLine($"# device={device.Name} gdb={device.Qemu.GdbEndpoint}");
			keys++;
		}
		else if (int.TryParse(device.Config.QemuGdb, out var gdbPort))
		{
			session.SendLine($"# device={device.Name} gdb=tcp://{host.LabIp}:{gdbPort}");
			keys++;
		}

		var image = device.TryLoadImage(out _);

		if (image != null)
		{
			session.SendLine($"# device={device.Name} image={image.ArtifactName}");
			session.SendLine($"# device={device.Name} image-size={image.Size}");
			session.SendLine($"# device={device.Name} image-forms={image.Manifest.Form}");
			keys += 3;

			if (!string.IsNullOrEmpty(image.Manifest.Build))
			{
				session.SendLine($"# device={device.Name} image-build={image.Manifest.Build}");
				keys++;
			}
		}

		session.SendLine($"OK device={device.Name} keys={keys}");
	}

	private static string ParseVerbatimTail(List<string> tokens, Dictionary<string, string> pairs)
	{
		var start = 1;

		if (tokens.Count > start && tokens[start].StartsWith("device=", StringComparison.Ordinal))
		{
			pairs["device"] = tokens[start]["device=".Length..];
			start++;
		}

		return tokens.Count > start ? tokens[start] : "";
	}

	private void BootOptionsCommand(Session session, Dictionary<string, string> pairs, string tail)
	{
		var device = RequireTarget(session, pairs);
		RequireLease(session, device);

		var options = tail.Trim();
		device.BootOptions = options.Length == 0 ? null : options;

		session.SendLine($"OK device={device.Name} options=\"{options.Replace("\\", "\\\\").Replace("\"", "\\\"")}\"");
	}

	// Image retrieval (v2): the device's filed image leaves
	// the lab as counted blocks - the manifest first, then the
	// artifact (kind=image) or the loose set (kind=file blocks
	// named by their image-root-relative paths). The mirror of
	// the upload form in 4.1.
	private void PackageImage(Session session, Dictionary<string, string> pairs)
	{
		if (pairs.Keys.Any(key => key != "device"))
			throw new LabException("bad-command", "package accepts only [device=<selector>].");

		var device = RequireTarget(session, pairs);
		RequireLease(session, device);
		var image = device.TryLoadImage(out var loadError)
			?? throw new LabException("unknown-image", loadError ?? $"No image is filed for device {device.Name}.");
		var (fileName, size) = ComposerIntegration.CreateReadbackPackage(device.Folder, image);
		session.SendLine($"OK device={device.Name} package={fileName} size={size}");
	}

	private void GetImage(Session session, Dictionary<string, string> pairs)
	{
		var device = RequireTarget(session, pairs);
		var image = device.TryLoadImage(out var loadError)
			?? throw new LabException("unknown-image", loadError ?? $"No image is filed for device {device.Name}.");

		if (image.IsComposerPackage)
		{
			if (!image.IsPackageImage)
				throw new LabException("unknown-image", "The filed Composer package does not contain a finished image.");
			session.SendDataFromFile("package", device.Name, "package.zip", image.ComposerPackagePath);
			session.SendLine($"OK device={device.Name} image={image.Identity} size={new FileInfo(image.ComposerPackagePath).Length}");
			return;
		}

		var imageFolder = DeviceImage.ImageFolder(device.Folder);
		if (File.Exists(Path.Combine(imageFolder, "package-specification.txt")))
		{
			var readback = ComposerIntegration.CreateReadbackPackage(device.Folder, image);
			var packagePath = Path.Combine(device.Folder, readback.FileName);
			session.SendDataFromFile("package", device.Name, readback.FileName, packagePath);
			session.SendLine($"OK device={device.Name} image={image.Identity} size={readback.Size}");
			return;
		}

		var folder = DeviceImage.ImageFolder(device.Folder);
		long total = 0;

		void Send(string kind, string name, string path)
		{
			session.SendDataFromFile(kind, device.Name, name, path);
			total += new FileInfo(path).Length;
		}

		Send("manifest", ImageManifest.FileName, Path.Combine(folder, ImageManifest.FileName));

		if (image.Manifest.IsLoose)
		{
			Send("file", image.ArtifactName, Path.Combine(folder, image.ArtifactName));

			foreach (var entry in image.Manifest.Files)
				Send("file", Path.Combine("files", entry.Path), Path.Combine(folder, "files", entry.Path));
		}
		else
		{
			Send("image", image.ArtifactName, Path.Combine(folder, image.ArtifactName));
		}

		session.SendLine($"OK device={device.Name} image={image.Identity} size={total}");
	}

	private async Task FileImageAsync(Session session, Dictionary<string, string> pairs)
	{
		var device = RequireTarget(session, pairs);
		RequireLease(session, device);

		if (pairs.Keys.Any(key => key is not ("device" or "image" or "kernel" or "manifest" or "platform")))
			throw new LabException("bad-command", "file accepts image= or kernel=, optional manifest= and platform=, and optional device=.");

		var hasImage = pairs.TryGetValue("image", out var imagePath);
		var hasKernel = pairs.TryGetValue("kernel", out var kernelPath);
		var suppliedPlatform = pairs.GetValueOrDefault("platform");

		if (hasImage == hasKernel)
			throw new LabException("bad-value", "file requires exactly one of image=<path> or kernel=<path>.");

		if (hasKernel)
		{
			if (pairs.ContainsKey("manifest"))
				throw new LabException("bad-value", "file kernel does not accept a manifest.");

			if (!File.Exists(kernelPath))
				throw new LabException("bad-value", $"Kernel path does not exist on the lab's filesystem: {kernelPath}");

			var package = device.FileKernel(kernelPath, suppliedPlatform);
			SendWarnings(session, package.Warnings);
			session.SendLine($"OK device={device.Name} image={package.Identity} size={package.Size}");
			return;
		}

		var manifestPath = pairs.TryGetValue("manifest", out var manifest) ? manifest : null;

		if (IsUpload(imagePath) || IsUpload(manifestPath))
		{
			// Two-phase (protocol 4.1): every refusal that can
			// be known lands before the ready line - target,
			// lease, suffix - so a client never streams an
			// image into a refused upload.
			var gzip = UploadGzip(imagePath) || UploadGzip(manifestPath);
			session.SendLine("# ready");

			if (IsUpload(imagePath))
			{
				var uploaded = await ReceiveImageUploadAsync(session, gzip);
				try
				{
					var uploadedImage = device.FileImage(uploaded, Path.Combine(uploaded, ImageManifest.FileName), suppliedPlatform);
					SendWarnings(session, uploadedImage.Warnings);
					session.SendLine($"OK device={device.Name} image={uploadedImage.Identity} size={uploadedImage.Size}");
				}
				finally
				{
					Directory.Delete(uploaded, true);
				}

				return;
			}

			var manifestBlock = await session.ReadBlockAsync(gzip);

			if (manifestBlock.Kind != "manifest")
			{
				File.Delete(manifestBlock.TempPath);
				throw new LabException("bad-command", "A manifest=@upload upload carries one kind=manifest block.");
			}

			try
			{
				var image = device.FileImage(imagePath, manifestBlock.TempPath, suppliedPlatform);
				SendWarnings(session, image.Warnings);
				session.SendLine($"OK device={device.Name} image={image.Identity} size={image.Size}");
			}
			finally
			{
				File.Delete(manifestBlock.TempPath);
			}

			return;
		}

		var filed = device.FileImage(imagePath, manifestPath, suppliedPlatform);
		SendWarnings(session, filed.Warnings);
		session.SendLine($"OK device={device.Name} image={filed.Identity} size={filed.Size}");
	}

	private static void SendWarnings(Session session, IReadOnlyList<string> warnings)
	{
		foreach (var warning in warnings)
			session.SendLine("# warning " + warning);
	}

	private static bool IsUpload(string value) => value != null && value.StartsWith("@upload");

	// The upload's compression (protocol 4.1): @upload is
	// plain, @upload-gzip is gzip, anything else is refused -
	// before the ready line, so nothing is ever sent.
	private static bool UploadGzip(string value)
	{
		if (!IsUpload(value))
			return false;

		return value switch
		{
			"@upload" => false,
			"@upload-gzip" => true,
			_ => throw new LabException("unsupported", $"Upload form \"{value}\" names a compression the lab does not support (only @upload and @upload-gzip)."),
		};
	}

	// Receive one uploaded image into a fresh temp folder, in
	// exactly the shape a local filing source has: manifest.txt
	// at the root, the artifact beside it, payload under files/.
	// The manifest block comes first and says what else to
	// expect; blocks land by their announced names, path-checked
	// against the temp root.
	private async Task<string> ReceiveImageUploadAsync(Session session, bool gzip)
	{
		var root = Path.Combine(Path.GetTempPath(), "mosa-lab-upload-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(root);

		try
		{
			var manifestBlock = await session.ReadBlockAsync(gzip);

			if (manifestBlock.Kind != "manifest")
			{
				File.Delete(manifestBlock.TempPath);
				throw new LabException("bad-command", "An image upload starts with a kind=manifest block.");
			}

			File.Move(manifestBlock.TempPath, Path.Combine(root, ImageManifest.FileName));
			var manifest = ImageManifest.Load(Path.Combine(root, ImageManifest.FileName));

			if (manifest.Form == "build")
			{
				// A build manifest's payload travels as file
				// blocks named by their build-home-relative
				// paths; the lab composes from the temp folder.
				File.Move(Path.Combine(root, ImageManifest.FileName), Path.Combine(root, ImageManifest.BuildFileName));

				foreach (var name in DeviceImage.BuildPayloadNames(Path.Combine(root, ImageManifest.BuildFileName)))
					await ReceiveNamedBlockAsync(session, gzip, root, name, "file");

				return root;
			}

			if (manifest.IsLoose)
			{
				var artifact = manifest.Artifact
					?? throw new LabException("bad-image", "A loose-set manifest must name its artifact (the kernel) to be uploaded.");

				await ReceiveNamedBlockAsync(session, gzip, root, artifact, "file");

				foreach (var entry in manifest.Files)
					await ReceiveNamedBlockAsync(session, gzip, root, Path.Combine("files", entry.Path), "file");
			}
			else
			{
				var artifact = manifest.Artifact
					?? throw new LabException("bad-image", "A disk-image manifest must name its artifact to be uploaded.");

				await ReceiveNamedBlockAsync(session, gzip, root, artifact, "image");
			}

			return root;
		}
		catch
		{
			Directory.Delete(root, true);
			throw;
		}
	}

	private async Task ReceiveNamedBlockAsync(Session session, bool gzip, string root, string expectedName, string expectedKind)
	{
		var block = await session.ReadBlockAsync(gzip);

		try
		{
			if (block.Kind != expectedKind || block.Name != expectedName)
				throw new LabException("bad-command", $"Expected a kind={expectedKind} block named \"{expectedName}\", got kind={block.Kind} name=\"{block.Name}\".");

			var target = SafeJoin(root, expectedName);
			Directory.CreateDirectory(Path.GetDirectoryName(target));
			File.Move(block.TempPath, target);
		}
		catch
		{
			if (File.Exists(block.TempPath))
				File.Delete(block.TempPath);

			throw;
		}
	}

	private static string SafeJoin(string root, string name)
	{
		if (string.IsNullOrEmpty(name) || Path.IsPathRooted(name))
			throw new LabException("bad-command", $"An upload block name must be a relative path, got \"{name}\".");

		var full = Path.GetFullPath(Path.Combine(root, name));

		if (!full.StartsWith(Path.GetFullPath(root) + Path.DirectorySeparatorChar))
			throw new LabException("bad-command", $"An upload block name escapes its folder: \"{name}\".");

		return full;
	}

	private async Task StageAsync(Session session, Dictionary<string, string> pairs)
	{
		if (pairs.TryGetValue("device", out var selector) && selector.StartsWith("(") && selector.EndsWith(")"))
		{
			foreach (var name in selector[1..^1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
			{
				var listed = host.Devices.Find(name);

				if (listed == null)
				{
					session.SendLine($"ERR device={name} code=unknown-device No device matches \"{name}\".");
					continue;
				}

				try
				{
					var staged = await StageOneAsync(session, listed, pairs, null);
					session.SendLine($"OK device={listed.Name} staged image={staged.Image.Identity}");
				}
				catch (LabException exception)
				{
					session.SendLine($"ERR device={listed.Name} code={exception.Code} {exception.Message}");
				}
			}

			return;
		}

		var device = RequireTarget(session, pairs);
		var single = await StageOneAsync(session, device, pairs, null);
		session.SendLine($"OK device={device.Name} staged image={single.Image.Identity}");
	}

	private async Task<StagedImage> StageOneAsync(Session session, Device device, Dictionary<string, string> pairs, string token)
	{
		SerialLogValidation checks = null;
		string checksName = null;
		var checksAllContains = false;

		RequireLease(session, device);

		if (pairs.TryGetValue("image", out var imagePath))
		{
			if (IsUpload(imagePath))
			{
				session.SendLine("# ready");
				var uploaded = await ReceiveImageUploadAsync(session, UploadGzip(imagePath));

				try
				{
					device.FileImage(uploaded, Path.Combine(uploaded, ImageManifest.FileName), pairs.GetValueOrDefault("platform"));
				}
				finally
				{
					Directory.Delete(uploaded, true);
				}
			}
			else
			{
				var manifestPath = pairs.TryGetValue("manifest", out var manifest) ? manifest : null;
				device.FileImage(imagePath, manifestPath, pairs.GetValueOrDefault("platform"));
			}
		}

		var filedImage = device.TryLoadImage(out var loadError)
			?? throw new LabException("unknown-image", loadError ?? $"No image is filed for device {device.Name}.");

		if (device.Config?.Platform is { } ceiling && filedImage.Manifest.Platform != "unknown" && !filedImage.MatchesPlatform(ceiling))
			throw new LabException("platform-mismatch", $"Image platform {filedImage.Manifest.Platform} exceeds device {device.Name}'s ceiling {ceiling}.");

		var isPxeDevice = device.Config?.Kind == "physical";
		var isDirectKernelBoot = device.Config?.Kind == "virtual-qemu"
			&& string.Equals(device.Config.QemuBoot, "kernel", StringComparison.OrdinalIgnoreCase);
		var requiresOnImageBootloader = device.Config?.Kind == "virtual-qemu" && !isDirectKernelBoot;
		var kernelFile = filedImage.Manifest.IsLoose
			|| (isPxeDevice || isDirectKernelBoot) && (filedImage.Manifest.KernelFile != null || filedImage.IsComposerPackage || filedImage.IsPackageImage)
			? DeviceImage.LooseKernelName
			: filedImage.Manifest.KernelFile ?? filedImage.ArtifactName;
		var bootOptions = device.BootOptions?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
		var limine = LimineConfig.Generate(filedImage.Manifest, new LimineOptions(host.LabIp, host.BoundPort, token, kernelFile, bootOptions));
		var image = ComposerIntegration.ComposeForStage(device.Folder, device.Config?.Platform, device.Config?.QemuFirmware,
			requiresOnImageBootloader, limine, pairs.GetValueOrDefault("platform"), host.Options.Home) ?? filedImage;

		SendWarnings(session, image.Warnings);

		if (device.Config?.Platform is { } platform && image.Manifest.Platform != "unknown" && !image.MatchesPlatform(platform))
			throw new LabException("platform-mismatch", $"Image platform {image.Manifest.Platform} exceeds device {device.Name}'s ceiling {platform}.");

		string checksText = null;

		if (pairs.TryGetValue("checks", out var checksPath))
		{
			if (IsUpload(checksPath))
			{
				session.SendLine("# ready");
				var block = await session.ReadBlockAsync(UploadGzip(checksPath));

				try
				{
					if (block.Kind != "checks")
						throw new LabException("bad-command", "A checks=@upload upload carries one kind=checks block.");

					checksText = File.ReadAllText(block.TempPath);

					try
					{
						checks = SerialLogValidation.Parse(checksText);
						checksName = block.Name ?? "checks.txt";
						checksAllContains = AllContains(checksText);
					}
					catch (FormatException exception)
					{
						throw new LabException("bad-checks", exception.Message);
					}
				}
				finally
				{
					File.Delete(block.TempPath);
				}
			}
			else
			{
				if (!File.Exists(checksPath))
					throw new LabException("bad-value", $"Checks path does not exist on the lab's filesystem: {checksPath}");

				checksText = File.ReadAllText(checksPath);

				try
				{
					checks = SerialLogValidation.Parse(checksText);
					checksName = Path.GetFileName(checksPath);
					checksAllContains = AllContains(checksText);
				}
				catch (FormatException exception)
				{
					throw new LabException("bad-checks", exception.Message);
				}
			}
		}

		var instance = image.Stage(device.Folder, limine, persistLimineConfig: !(isPxeDevice || isDirectKernelBoot));

		if (checksText != null)
			File.WriteAllText(Path.Combine(instance.Folder, "checks.txt"), checksText);

		device.LastInstance = instance;

		if (instance.LimineNote != null)
			host.Log.Write("image", $"device {device.Name}: {instance.LimineNote}");

		if (device.Config?.Kind == "physical")
		{
			// Start PXE services before power-on; boot programs are served over TFTP.
			host.Pxe.EnsureStarted();
		}

		return new StagedImage(image, checks, checksName, checksAllContains);
	}

	// What a stage produced: the image, plus the run's checks
	// when any were given (a plain stage leaves them null).
	sealed record StagedImage(DeviceImage Image, SerialLogValidation Checks, string ChecksName, bool ChecksAllContains);

	private void Register(Session session, Dictionary<string, string> pairs, List<string> bare)
	{
		var ifMissing = false;
		var replace = bare.Contains("-override");

		if (bare.Any(word => word is not ("device" or "-override")))
			throw new LabException("bad-command", "register accepts only device and -override as bare words.");

		if (pairs.Remove("if-missing", out var ifMissingText) && !bool.TryParse(ifMissingText, out ifMissing))
			throw new LabException("bad-value", "if-missing must be true or false.");

		if (replace && ifMissing)
			throw new LabException("bad-value", "-override and if-missing=true cannot be combined.");

		if (replace && !pairs.ContainsKey("mac"))
			throw new LabException("bad-value", "register -override requires an explicit mac=.");

		if (ifMissing && (!pairs.ContainsKey("mac") || !pairs.ContainsKey("kind") || !pairs.ContainsKey("platform")
			|| pairs.Keys.Any(key => key is not ("name" or "mac" or "kind" or "platform" or "template"))))
			throw new LabException("bad-value", "register if-missing=true requires name, mac, kind and platform only; use config for other settings.");

		DeviceTemplates.Merge(host.Options.Home, pairs);

		if (!pairs.TryGetValue("mac", out var macText))
		{
			if (pairs.TryGetValue("kind", out var kind) && kind == "virtual-qemu")
			{
				macText = host.Devices.AssignMac();
				pairs["mac"] = macText;
			}
			else
			{
				throw new LabException("bad-value", "register requires mac= (only kind=virtual-qemu may omit it).");
			}
		}

		if (!pairs.TryGetValue("name", out var nameText) || nameText.Length == 0)
			throw new LabException("bad-command", "register requires name=<name>.");

		var mac = MacAddress.Normalize(macText) ?? throw new LabException("bad-value", $"mac \"{macText}\" is not a MAC address.");

		if (pairs.GetValueOrDefault("power-device") == "none")
			pairs.Remove("power-device");

		if (!DeviceConfig.TryParse(TextOf(pairs), out var config, out var error))
			throw new LabException("bad-value", error);

		PowerDriver.ValidateConfig(host, config);
		var existing = host.Devices.Find(mac);
		var sameName = host.Devices.Find(nameText);

		if (replace && sameName != null && sameName != existing)
			throw new LabException("already-registered", $"Device name {nameText} is already registered with a different MAC.");

		if (existing != null && replace)
		{
			// Claimed so no other session can take it while it is replaced.
			if (!existing.TryAcquireLease(session, out var busyDetail))
				throw new LabException("device-busy", busyDetail);

			if (existing.ActiveRun != null || (existing.Qemu != null && existing.Qemu.IsRunning))
				throw new LabException("device-busy", $"device {existing.Name} is running; stop it before overriding registration.");

			host.Devices.Unregister(existing);
			host.ForgetDevice(existing);
			host.Log.Write("registry", $"device {existing.Name} ({existing.Mac}) removed by registration override, including its image and run history.");
			existing = null;
		}

		if (existing != null)
		{
			if (!ifMissing)
				throw new LabException("already-registered", $"MAC {mac} is already registered; use config to change it.");

			if (existing.Config == null || existing.Mac != mac || existing.Name != config.Name || existing.Config.Kind != config.Kind || existing.Config.Platform != config.Platform)
				throw new LabException("already-registered", $"MAC {mac} belongs to a device with different or invalid identity.");

			RequireLease(session, existing);
			session.SendLine($"OK device={existing.Name} mac={existing.Mac} existing");
			return;
		}

		if (ifMissing && host.Devices.Find(nameText) != null)
			throw new LabException("already-registered", $"Device name {nameText} is already registered with a different MAC.");

		var device = host.Devices.Register(config, session);
		SendLeaseGranted(session, device);
		host.SendDeviceChanged(device.Name, "registered");
		session.SendLine($"OK device={device.Name} mac={device.Mac} registered");
	}

	private void Clone(Session session, Dictionary<string, string> pairs, List<string> bare)
	{
		if (bare.Count > 0 || pairs.Keys.Any(key => key is not ("device" or "name" or "mac")))
			throw new LabException("bad-command", "clone takes [device=<selector>] name=<name> [mac=<mac>].");

		var source = RequireTarget(session, pairs);

		if (!pairs.TryGetValue("name", out var name) || name.Length == 0)
			throw new LabException("bad-command", "clone requires name=<name>.");

		if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
			throw new LabException("bad-value", $"name \"{name}\" is not usable as a device folder name.");

		string mac = null;

		if (pairs.TryGetValue("mac", out var macText))
			mac = MacAddress.Normalize(macText) ?? throw new LabException("bad-value", $"mac \"{macText}\" is not a MAC address.");

		var device = host.Devices.Clone(source, name, mac, source.Config.PowerDevice);
		host.SendDeviceChanged(device.Name, "registered");
		session.SendLine($"OK device={device.Name} mac={device.Mac} cloned-from={source.Name}");
	}

	private void Config(Session session, Dictionary<string, string> pairs)
	{
		if (pairs.GetValueOrDefault("device") == "all")
		{
			if (pairs.Count != 2 || pairs.GetValueOrDefault("power-device") != "none")
				throw new LabException("bad-value", "config device=all only accepts power-device=none.");

			lock (host.Devices.SyncRoot)
			{
				var targets = host.Devices.Devices.Where(device => device.Config?.PowerDevice != null).ToArray();

				RequireLeases(session, targets);

				foreach (var target in targets)
				{
					if (target.Config.PowerDevice != null)
						target.ApplyConfig(target.Config with { PowerDevice = null });

					host.SendDeviceChanged(target.Name, "config");
					session.SendLine($"# device={target.Name} power-device=none");
				}

				session.SendLine($"OK devices={targets.Length}");
			}

			return;
		}

		var device = RequireTarget(session, pairs);
		RequireLease(session, device);

		if (device.Config == null)
			throw new LabException("bad-config", device.ConfigError ?? "The device has no usable configuration.");

		DeviceTemplates.Merge(host.Options.Home, pairs);
		var merged = new Dictionary<string, string>(StringComparer.Ordinal);

		foreach (var line in device.Config.ToText().Split('\n'))
		{
			if (line.Length == 0)
				continue;

			var split = line.IndexOf('=');
			merged[line[..split]] = line[(split + 1)..];
		}

		var keys = new List<string>();

		foreach (var pair in pairs)
		{
			if (pair.Key == "device")
				continue;

			if (!DeviceConfig.KnownKeys.Contains(pair.Key))
				throw new LabException("unknown-key", $"Unknown device key \"{pair.Key}\".");

			if (pair.Key == "power-device" && pair.Value == "none")
				merged.Remove(pair.Key);
			else
				merged[pair.Key] = pair.Value;

			keys.Add(pair.Key);
		}

		if (!DeviceConfig.TryParse(TextOf(merged), out var config, out var error))
			throw new LabException("bad-value", error);

		var clearMapping = pairs.GetValueOrDefault("power-device") == "none";

		if (!clearMapping)
			PowerDriver.ValidateConfig(host, config);

		device.ApplyConfig(config);

		// The folder suffix follows name= when the device is idle.
		host.Devices.RenameFolderIfIdle(device);
		host.SendDeviceChanged(device.Name, "config");

		session.SendLine($"OK device={device.Name} updated keys={string.Join(",", keys)}");
	}

	private void ConfigLab(Session session, Dictionary<string, string> pairs)
	{
		var keys = new List<string>();

		foreach (var pair in pairs)
		{
			switch (pair.Key)
			{
				case "keep-runs" when int.TryParse(pair.Value, out var keepRuns) && keepRuns >= 0:
					host.Config.KeepRuns = keepRuns;
					break;

				case "keep-runs":
					throw new LabException("bad-value", $"Bad value for {pair.Key}: \"{pair.Value}\".");

				default:
					throw new LabException("unknown-key", $"Unknown lab key \"{pair.Key}\".");
			}

			keys.Add(pair.Key);
		}

		host.SaveConfig();
		session.SendLine($"OK lab updated keys={string.Join(",", keys)}");
	}

	private void ShowLab(Session session)
	{
		var keys = 0;

		foreach (var pair in host.Config.ToValues())
		{
			session.SendLine($"# lab {pair.Key}={pair.Value}");
			keys++;
		}

		session.SendLine($"OK lab keys={keys}");
	}

	private void DeviceCommand(Session session, string command, Dictionary<string, string> pairs)
	{
		var device = RequireTarget(session, pairs);

		switch (command)
		{
			case "unregister":
				if (!host.Devices.TryUnregisterIdle(device, session))
					throw new LabException("device-busy", device.BusyDetail(session) ?? $"device {device.Name} is running.");

				host.ForgetDevice(device);
				host.SendDeviceChanged(device.Name, "unregistered");

				session.SendLine($"OK device={device.Name} unregistered");
				return;

			case "enable":
			case "disable":
				RequireLease(session, device);

				if (device.Config == null)
					throw new LabException("bad-config", device.ConfigError ?? "The device has no usable configuration.");

				var enabled = command == "enable";

				if (device.Config.Enabled != enabled)
				{
					var merged = new Dictionary<string, string>(StringComparer.Ordinal);

					foreach (var line in device.Config.ToText().Split('\n'))
					{
						if (line.Length == 0)
							continue;

						var split = line.IndexOf('=');
						merged[line[..split]] = line[(split + 1)..];
					}

					merged["enabled"] = enabled ? "true" : "false";

					if (!DeviceConfig.TryParse(TextOf(merged), out var config, out var error))
						throw new LabException("bad-value", error);

					device.ApplyConfig(config);
					host.SendDeviceChanged(device.Name, enabled ? "enabled" : "disabled");
				}

				session.SendLine($"OK device={device.Name} enabled={(enabled ? "true" : "false")}");
				return;
		}
	}

	private void Status(Session session)
	{
		session.SendLine($"# lab instance={host.InstanceId} port={host.BoundPort} devices={host.Devices.Devices.Count}");

		foreach (var device in host.Devices.Devices)
		{
			var line = $"# device={device.Name} state={DeviceState(device)}";

			if (PowerDriver.HasPowerMethod(device))
			{
				var power = device.PowerState;
				line += $" power={power.Stage}";

				if (power.Stage != "off" && power.Since is { } since)
					line += $" power-since={since:O}";
			}

			if (device.Activity is { } activity)
			{
				line += $" activity={activity.Status}";

				if (activity.Description != null)
					line += $" activity-description={DeviceActivity.QuoteText(activity.Description)}";
			}

			session.SendLine(line);
		}

		session.SendLine("OK status");
	}

	private void Log(Session session, Dictionary<string, string> pairs)
	{
		if (pairs.ContainsKey("lines") && !pairs.ContainsKey("device") && !pairs.ContainsKey("run"))
		{
			var lines = int.TryParse(pairs["lines"], out var parsed) ? parsed : 50;
			var tail = host.Log.Tail(lines);

			foreach (var line in tail)
				session.SendLine("# " + line);

			session.SendLine($"OK lines={tail.Count}");
			return;
		}

		if (pairs.Keys.Any(key => key is not ("device" or "run")))
			throw new LabException("bad-command", "log takes [device=<selector>] [run=<id>].");

		var device = RequireTarget(session, pairs);
		var runsFolder = Path.Combine(device.Folder, "runs");
		string folder = null;

		if (Directory.Exists(runsFolder))
		{
			if (pairs.TryGetValue("run", out var runId))
				folder = Directory.EnumerateDirectories(runsFolder).FirstOrDefault(name => name.EndsWith("-" + runId, StringComparison.Ordinal));
			else if (device.ActiveRun != null)
				folder = device.ActiveRun.Folder;
			else
				folder = Directory.EnumerateDirectories(runsFolder).OrderByDescending(name => name, StringComparer.Ordinal).FirstOrDefault();
		}

		if (folder == null)
			throw new LabException("unknown-run", $"Device {device.Name} has no matching run log.");

		var id = Path.GetFileName(folder).Split('-')[^1];
		var path = Path.Combine(folder, "serial.log");

		if (!File.Exists(path))
			throw new LabException("unknown-run", $"Run {id} on device {device.Name} has no serial log.");

		using var source = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
		using var destination = new MemoryStream();
		source.CopyTo(destination);
		var payload = destination.ToArray();
		session.SendData("log", device.Name, id, "binary", payload);
		session.SendLine($"OK device={device.Name} run={id} bytes={payload.Length}");
	}

	private void Prune(Session session, bool dryRun)
	{
		var pruned = host.Devices.PruneAllRuns(host.Config.KeepRuns, dryRun);
		session.SendLine(dryRun ? $"OK pruned={pruned} dry-run" : $"OK pruned={pruned}");
	}

	private void Cleanup(Session session)
	{
		var removed = host.Devices.CleanupUnregisteredFolders();

		foreach (var folder in removed)
			session.SendLine($"# cleanup folder={Path.GetFileName(folder)} action=delete");

		session.SendLine($"OK cleaned folders={removed.Count}");
	}

	private void UnregisterCategory(Session session, string category)
	{
		var removed = host.Devices.UnregisterCategory(category, session);

		foreach (var device in removed)
		{
			host.ForgetDevice(device);
			host.SendDeviceChanged(device.Name, "unregistered");
			session.SendLine($"# device={device.Name} unregistered");
		}

		session.SendLine($"OK unregistered={removed.Count}");
	}

	private async Task RunCommandAsync(Session session, Dictionary<string, string> pairs)
	{
		if (pairs.TryGetValue("device", out var selector) && selector.StartsWith("(") && selector.EndsWith(")"))
		{
			foreach (var name in selector[1..^1].Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
			{
				var listed = host.Devices.Find(name);

				if (listed == null)
				{
					session.SendLine($"ERR device={name} code=unknown-device No device matches \"{name}\".");
					continue;
				}

				try
				{
					var run = await RunOneAsync(session, listed, pairs);
					session.SendLine($"OK device={listed.Name} run={run.Id} started");
				}
				catch (LabException exception)
				{
					session.SendLine($"ERR device={listed.Name} code={exception.Code} {exception.Message}");
				}
			}

			return;
		}

		var device = RequireTarget(session, pairs);
		var started = await RunOneAsync(session, device, pairs);
		session.SendLine($"OK device={device.Name} run={started.Id} started");
	}

	private async Task<Run> RunOneAsync(Session session, Device device, Dictionary<string, string> pairs)
	{
		RequireLease(session, device);

		if (device.ActiveRun != null)
			throw new LabException("device-busy", $"device {device.Name} is already running run={device.ActiveRun.Id}.");

		if (pairs.TryGetValue("serial", out var mode))
		{
			if (mode is not ("milestones" or "hex" or "text"))
				throw new LabException("bad-value", $"serial mode \"{mode}\" is not milestones, hex, or text.");

			session.SetSerialMode(device, mode);
		}

		var sequence = host.NextRunSequence();
		var token = host.TokenFor(sequence);
		var staged = await StageOneAsync(session, device, pairs, token);
		var image = staged.Image;
		var checks = staged.Checks;
		var checksName = staged.ChecksName;
		var checksAllContains = staged.ChecksAllContains;

		if (device.Config?.Kind == "virtual-qemu" && image.Manifest.IsLoose)
			throw Unsupported("QEMU runs boot disk images in this build; loose images are for PXE devices");
		if (device.Config?.Kind == "physical" && checks != null && device.Config.Serial == null)
			throw new LabException("no-serial", $"Device {device.Name} has no serial channel to check against.");

		var timeout = pairs.TryGetValue("timeout", out var timeoutText) && int.TryParse(timeoutText, out var parsed) && parsed > 0 ? parsed : 120;

		return host.BeginRun(session, device, sequence.ToString(), token, timeout, checks, checksName, image, checksAllContains);
	}

	private void AbortCommand(Session session, Dictionary<string, string> pairs)
	{
		Run run;

		if (pairs.TryGetValue("run", out var runId))
		{
			run = host.FindActiveRun(runId) ?? throw new LabException("unknown-run", $"Run {runId} is not active.");
		}
		else
		{
			var device = RequireTarget(session, pairs);
			run = device.ActiveRun ?? throw new LabException("unknown-run", $"Device {device.Name} has no active run.");
		}

		if (run.Owner != session && !run.Owner.Ended)
			throw new LabException("device-busy", $"run={run.Id} belongs to another session; only its owner aborts it while connected.");

		host.AbortRun(run);
		session.SendLine($"OK device={run.Device.Name} run={run.Id} aborting");
	}

	private async Task PowerOnQemuAsync(Session session, Device device)
	{
		if (device.Qemu != null && device.Qemu.IsRunning)
			return;

		if (device.LastInstance == null)
			await StageOneAsync(session, device, new Dictionary<string, string>(), null);

		host.StartQemuManually(device, Path.Combine(device.InstanceFolder, "serial-live.log"));
	}

	private IReadOnlyList<Device> PowerPolicyTargets(Session session, Dictionary<string, string> pairs)
	{
		if (pairs.Keys.Any(key => key != "device"))
			throw new LabException("bad-command", "Only device=<selector> is accepted by this command.");

		return pairs.TryGetValue("device", out var selector) && selector == "all"
			? host.Devices.Devices
			: new[] { RequireTarget(session, pairs) };
	}

	private void OnDisconnectCommand(Session session, Dictionary<string, string> pairs, List<string> bare)
	{
		if (bare.Count != 1 || bare[0] is not ("shutdown" or "keep"))
			throw new LabException("bad-command", "on-disconnect needs shutdown or keep.");

		lock (host.Devices.SyncRoot)
		{
			var targets = PowerPolicyTargets(session, pairs);

			RequireLeases(session, targets);

			foreach (var device in targets)
			{
				device.OnDisconnectPolicy = bare[0];
				session.SendLine($"{(pairs.GetValueOrDefault("device") == "all" ? "#" : "OK")} device={device.Name} on-disconnect={bare[0]}");
			}

			if (pairs.GetValueOrDefault("device") == "all")
				session.SendLine($"OK devices={targets.Count}");
		}
	}

	private async Task PowerOffCommandAsync(Session session, Dictionary<string, string> pairs, List<string> bare)
	{
		if (bare.Count is < 1 or > 2)
			throw new LabException("bad-command", "power off accepts one duration in seconds or none.");

		double? seconds = null;

		if (bare.Count == 2 && !DeviceConfig.TryPowerOffSeconds(bare[1], out seconds))
			throw new LabException("bad-value", "The power-off duration must be nonnegative seconds, no greater than 2147483647, or none.");

		IReadOnlyList<Device> targets;

		lock (host.Devices.SyncRoot)
		{
			targets = PowerPolicyTargets(session, pairs);

			RequireLeases(session, targets);

			if (bare.Count == 2)
			{
				foreach (var device in targets)
				{
					host.SetPowerOff(device, seconds);
					var value = seconds?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "none";
					session.SendLine($"{(pairs.GetValueOrDefault("device") == "all" ? "#" : "OK")} device={device.Name} off-in={value}");
				}

				if (pairs.GetValueOrDefault("device") == "all")
					session.SendLine($"OK devices={targets.Count}");

				return;
			}

			foreach (var device in targets)
				host.ClearPowerOff(device);
		}

		foreach (var device in targets)
		{
			await host.PowerOffDeviceAsync(device);
			session.SendLine($"{(pairs.GetValueOrDefault("device") == "all" ? "#" : "OK")} device={device.Name} power=off");
		}

		if (pairs.GetValueOrDefault("device") == "all")
			session.SendLine($"OK devices={targets.Count}");
	}

	private static string OffInField(Device device) => device.OffInSeconds is { } seconds ? $" off-in={seconds}" : "";

	private async Task PowerCommandAsync(Session session, Dictionary<string, string> pairs, List<string> bare)
	{
		var action = bare.Count > 0 ? bare[0] : throw new LabException("bad-command", "power needs on, off, cycle, or status.");

		if (pairs.ContainsKey("switch"))
		{
			PowerSwitchCommand(session, pairs, bare);
			return;
		}

		if (action == "off")
		{
			await PowerOffCommandAsync(session, pairs, bare);
			return;
		}

		if (bare.Count != 1 || pairs.Keys.Any(key => key != "device"))
			throw new LabException("bad-command", "power on, cycle, and status take no duration or extra parameters.");

		if (action == "status" && !pairs.ContainsKey("device") && session.Selected == null)
		{
			var count = 0;

			foreach (var each in host.Devices.Devices)
			{
				var status = PowerStatus(each);
				session.SendLine($"# device={each.Name} power={status.State} source={PowerSource(each)}{status.Since}{OffInField(each)}");
				count++;
			}

			session.SendLine($"OK devices={count}");
			return;
		}

		var device = RequireTarget(session, pairs);

		switch (action)
		{
			case "status":
				var status = PowerStatus(device);
				session.SendLine($"# device={device.Name} power={status.State} source={PowerSource(device)}{status.Since}{OffInField(device)}");
				session.SendLine($"OK device={device.Name} power={status.State}");
				return;

			case "on":
			case "cycle":
				RequireLease(session, device);

				if (device.Config?.Kind == "physical")
				{
					if (action == "on")
						PowerDriver.On(host, device);
					else
						PowerDriver.Cycle(host, device);

					session.SendLine($"OK device={device.Name} power=on");
					return;
				}

				if (device.Config?.Kind != "virtual-qemu")
					throw Unsupported("power for this device kind");

				if (action == "cycle" && device.Qemu?.IsRunning == true)
					await host.PowerOffDeviceAsync(device);

				await PowerOnQemuAsync(session, device);
				session.SendLine($"OK device={device.Name} power=on");
				return;

			default:
				throw new LabException("bad-command", $"power \"{action}\" is not on, off, cycle, or status.");
		}
	}

	private void PowerSwitchCommand(Session session, Dictionary<string, string> pairs, List<string> bare)
	{
		if (pairs.Count != 1 || bare.Count != 1 || bare[0] is not ("on" or "off" or "cycle" or "status"))
			throw new LabException("bad-command", "power switch=<name|all> requires on, off, cycle, or status.");

		var selector = pairs["switch"];
		var all = selector == "all";
		var names = all ? host.PowerSwitchNames() : new[] { selector };

		foreach (var name in names)
		{
			try
			{
				if (!host.TryGetPowerSwitch(name, out var powerSwitch))
					throw new LabException("unknown-switch", $"No power switch matches {name}.");

				var state = DrivePowerSwitch(name, powerSwitch, bare[0]);

				if (all || bare[0] == "status")
					session.SendLine($"# switch={name} power={state}");
				else
					session.SendLine($"OK switch={name} power={state}");
			}
			catch (LabException exception) when (all)
			{
				session.SendLine($"# switch={name} error={exception.Code}");
			}
		}

		if (all)
			session.SendLine($"OK switches={names.Count}");
		else if (bare[0] == "status")
			session.SendLine("OK");
	}

	private string DrivePowerSwitch(string name, PowerSwitch powerSwitch, string action)
	{
		if (action == "status")
		{
			if (powerSwitch.Kind is "shelly-gen1" or "shelly-gen2" or "tasmota")
				return SwitchPowerHardware.GetStatus(powerSwitch).On ? "on" : "off";

			return host.SwitchPowerState(name);
		}

		void Set(bool on)
		{
			SwitchPowerHardware.Set(powerSwitch, on);
			host.RecordSwitchPower(name, on);
		}

		if (action == "cycle")
		{
			Set(false);
			Thread.Sleep(TimeSpan.FromSeconds(3));
			Set(true);
		}
		else
			Set(action == "on");

		return action == "off" ? "off" : "on";
	}

	private static (string State, string Since) PowerStatus(Device device)
	{
		if (!PowerDriver.HasPowerMethod(device))
			return ("unknown", "");

		var power = device.PowerState;
		var since = power.Stage != "off" && power.Since is { } timestamp ? $" power-since={timestamp:O}" : "";

		return (power.Stage, since);
	}

	private static string PowerSource(Device device)
	{
		if (device.Config?.Kind == "virtual-qemu")
			return "qemu";

		return string.IsNullOrEmpty(device.Config?.Power) ? "none" : device.Config.Power.Split('+')[0];
	}

	private async Task WakeCommandAsync(Session session, Dictionary<string, string> pairs)
	{
		var device = RequireTarget(session, pairs);

		RequireLease(session, device);

		if (device.Config?.Kind == "virtual-qemu")
		{
			await PowerOnQemuAsync(session, device);
		}
		else if (device.Config != null && device.Config.Wol)
		{
			WakeOnLan.Send(device.Mac);
		}
		else
		{
			throw Unsupported($"device {device.Name} has no Wake-on-LAN and is not a QEMU device");
		}

		session.SendLine($"OK device={device.Name} wake=sent");
	}

	private async Task ResetCommandAsync(Session session, Dictionary<string, string> pairs)
	{
		var device = RequireTarget(session, pairs);
		RequireLease(session, device);

		if (device.Config?.Kind != "virtual-qemu")
			throw Unsupported("reset for physical devices (power cycle) lands in a later increment");

		if (device.Qemu != null && device.Qemu.IsRunning)
		{
			try
			{
				device.Qemu.Qmp.SystemReset();
				host.ArmProfilePowerOff(device);
			}
			catch (IOException exception)
			{
				throw new LabException("internal", exception.Message);
			}
		}
		else
		{
			await PowerOnQemuAsync(session, device);
		}

		session.SendLine($"OK device={device.Name} reset");
	}

	private async Task GuestRebootAsync(Session session, Dictionary<string, string> pairs)
	{
		var device = RequireTarget(session, pairs);
		RequireLease(session, device);
		var timeout = pairs.TryGetValue("timeout", out var timeoutText) && int.TryParse(timeoutText, out var parsed) && parsed > 0 ? parsed : 30;

		if (device.Config?.Kind == "virtual-qemu" && device.Qemu != null && device.Qemu.IsRunning)
		{
			// Evidence (protocol 5.6): the QMP RESET event - the
			// reset an OS reboot ends in. Subscribed before the
			// reset is issued, so it cannot slip past.
			var reset = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
			void OnEvent(string name)
			{
				if (name == "RESET")
					reset.TrySetResult();
			}

			device.Qemu.Qmp.EventReceived += OnEvent;

			try
			{
				device.Qemu.Qmp.SystemReset();

				if (await Task.WhenAny(reset.Task, Task.Delay(TimeSpan.FromSeconds(timeout))) != reset.Task)
					throw new LabException("guest-unresponsive", $"device {device.Name} showed no reset within {timeout}s; the lab does not escalate.");
			}
			catch (IOException exception)
			{
				throw new LabException("internal", exception.Message);
			}
			finally
			{
				device.Qemu.Qmp.EventReceived -= OnEvent;
			}

			session.SendLine($"OK device={device.Name} rebooted");
			return;
		}

		// A guest connected back (protocol 5.6): the request
		// goes out on its stream, and the evidence is the guest
		// going away and returning.
		if (host.GuestBound(device))
		{
			if (!host.SendGuestRequest(device, "reboot"))
				throw new LabException("internal", $"The connect-back stream for device {device.Name} would not take the reboot request.");

			if (!await host.WaitGuestRebootAsync(device, timeout))
				throw new LabException("guest-unresponsive", $"device {device.Name} did not go away and return within {timeout}s; the lab does not escalate.");

			session.SendLine($"OK device={device.Name} rebooted");
			return;
		}

		throw Unsupported("guest requests need a running QEMU guest or a guest connected back (a physical guest with no connect-back cannot be asked)");
	}

	private async Task GuestShutdownAsync(Session session, Dictionary<string, string> pairs)
	{
		var device = RequireTarget(session, pairs);
		RequireLease(session, device);

		var timeout = pairs.TryGetValue("timeout", out var timeoutText) && int.TryParse(timeoutText, out var parsed) && parsed > 0 ? parsed : 30;

		if (device.Config?.Kind == "virtual-qemu" && device.Qemu != null && device.Qemu.IsRunning)
		{
			if (device.ActiveRun != null)
			{
				device.ActiveRun.GuestShutdown = true;

				try
				{
					device.Qemu.Qmp.SystemPowerdown();
				}
				catch (IOException exception)
				{
					device.ActiveRun.GuestShutdown = false;
					throw new LabException("internal", exception.Message);
				}

				var deadline = DateTimeOffset.Now + TimeSpan.FromSeconds(timeout);

				while (device.Qemu.IsRunning && DateTimeOffset.Now < deadline)
					await Task.Delay(100);

				if (device.Qemu.IsRunning)
				{
					device.ActiveRun.GuestShutdown = false;
					throw new LabException("guest-unresponsive", $"device {device.Name} did not shut down within {timeout}s; the lab does not escalate.");
				}

				// The run's terminal response is this command's answer.
				return;
			}

			try
			{
				device.Qemu.Qmp.SystemPowerdown();
			}
			catch (IOException exception)
			{
				throw new LabException("internal", exception.Message);
			}

			var shutdownDeadline = DateTimeOffset.Now + TimeSpan.FromSeconds(timeout);

			while (device.Qemu.IsRunning && DateTimeOffset.Now < shutdownDeadline)
				await Task.Delay(100);

			if (device.Qemu.IsRunning)
				throw new LabException("guest-unresponsive", $"device {device.Name} did not shut down within {timeout}s; the lab does not escalate.");

			session.SendLine($"OK device={device.Name} shutdown");
			return;
		}

		// A guest connected back (protocol 5.6): the request
		// goes out on its stream; the run's terminal response
		// (ERROR, guest-shutdown) is this command's answer, as
		// with QEMU above.
		if (device.ActiveRun != null && host.GuestBound(device))
		{
			device.ActiveRun.GuestShutdown = true;

			if (!host.SendGuestRequest(device, "shutdown"))
			{
				device.ActiveRun.GuestShutdown = false;
				throw new LabException("internal", $"The connect-back stream for device {device.Name} would not take the shutdown request.");
			}

			if (!await host.WaitGuestShutdownAsync(device, timeout))
			{
				device.ActiveRun.GuestShutdown = false;
				throw new LabException("guest-unresponsive", $"device {device.Name} did not shut down within {timeout}s; the lab does not escalate.");
			}

			host.CompleteGuestShutdown(device);
			return;
		}

		throw Unsupported("guest requests need a running QEMU guest or a guest connected back (a physical guest with no connect-back cannot be asked)");
	}

	private void FollowCommand(Session session, Dictionary<string, string> pairs, bool on)
	{
		var device = RequireTarget(session, pairs);
		session.SetFollowing(device, on);
		session.SendLine($"OK device={device.Name} following={(on ? "true" : "false")}");
	}

	private void SerialCommand(Session session, Dictionary<string, string> pairs)
	{
		var device = RequireTarget(session, pairs);

		if (!pairs.TryGetValue("mode", out var mode) || mode is not ("milestones" or "hex" or "text"))
			throw new LabException("bad-value", "serial needs mode=milestones, mode=hex, or mode=text.");

		session.SetSerialMode(device, mode);

		if (mode != "milestones" && device.Config?.Kind == "physical" && device.Config.Serial is { } serial && serial != "none")
			host.EnsureSerialSource(device);

		session.SendLine($"OK device={device.Name} serial-mode={mode}");
	}

	private void SendCommand(Session session, Dictionary<string, string> pairs, string tail)
	{
		var device = RequireTarget(session, pairs);
		RequireLease(session, device);
		var bytes = System.Text.Encoding.UTF8.GetBytes(ExpandEscapes(tail));

		if (device.Qemu != null && device.Qemu.IsRunning)
		{
			device.Qemu.SendSerial(bytes);
			session.SendLine($"OK device={device.Name} sent bytes={bytes.Length}");
			return;
		}

		if (device.Config?.Kind == "physical" && device.Config.Serial != null)
		{
			host.EnsureSerialSource(device).Write(bytes);
			session.SendLine($"OK device={device.Name} sent bytes={bytes.Length}");
			return;
		}

		throw new LabException("no-serial", $"Device {device.Name} has no connected serial channel.");
	}

	// True when every check in the file is a plain contains
	// check - the only shape whose mid-run pass can never be
	// revoked by later bytes (used for physical early pass).
	private static bool AllContains(string checksText)
	{
		var any = false;

		foreach (var raw in checksText.Split('\n'))
		{
			var line = raw.Trim();

			if (line.Length == 0 || line.StartsWith("#"))
				continue;

			var parts = line.Split(',');

			if (parts.Length < 3)
				return false;

			var verb = parts[2].Trim();

			if (!verb.StartsWith("contains") || verb.StartsWith("not-contains"))
				return false;

			any = true;
		}

		return any;
	}

	// The send escapes (protocol 5.10): \n \r \t \\ \xNN.
	private static string ExpandEscapes(string text)
	{
		var builder = new System.Text.StringBuilder();

		for (var i = 0; i < text.Length; i++)
		{
			if (text[i] != '\\' || i + 1 >= text.Length)
			{
				builder.Append(text[i]);
				continue;
			}

			switch (text[++i])
			{
				case 'n': builder.Append('\n'); break;
				case 'r': builder.Append('\r'); break;
				case 't': builder.Append('\t'); break;
				case '\\': builder.Append('\\'); break;

				case 'x' when i + 2 < text.Length && int.TryParse(text.AsSpan(i + 1, 2), System.Globalization.NumberStyles.HexNumber, null, out var value):
					builder.Append((char)value);
					i += 2;
					break;

				default:
					builder.Append(text[i]);
					break;
			}
		}

		return builder.ToString();
	}

	private void QmpCommand(Session session, Dictionary<string, string> pairs, string tail)
	{
		var device = RequireTarget(session, pairs);
		RequireLease(session, device);

		if (device.Config?.Kind != "virtual-qemu" || device.Qemu == null || !device.Qemu.IsRunning)
			throw Unsupported("qmp needs a running QEMU device");

		if (tail.Length == 0)
			throw new LabException("bad-command", "qmp needs a monitor command, e.g. qmp info registers.");

		string reply;

		try
		{
			reply = device.Qemu.Qmp.SendHumanMonitorCommand(tail);
		}
		catch (IOException exception)
		{
			throw new LabException("internal", exception.Message);
		}

		foreach (var line in (reply ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
			session.SendLine("# " + line.TrimEnd());

		session.SendLine($"OK device={device.Name} qmp");
	}

	private void ListRuns(Session session, Dictionary<string, string> pairs)
	{
		var count = 0;

		foreach (var device in host.Devices.Devices)
		{
			if (pairs.TryGetValue("device", out var selector) && host.Devices.Find(selector) != device)
				continue;

			var runsFolder = Path.Combine(device.Folder, "runs");

			if (!Directory.Exists(runsFolder))
				continue;

			foreach (var folder in Directory.EnumerateDirectories(runsFolder).OrderByDescending(name => name, StringComparer.Ordinal))
			{
				var record = ReadRunRecord(folder);

				if (record == null)
					continue;

				var result = record.TryGetValue("result", out var value) ? value : "RUNNING";
				var started = record.TryGetValue("started", out var start) ? start : "";
				session.SendLine($"# device={device.Name} run={record["run"]} result={result} started={started}");
				count++;
			}
		}

		session.SendLine($"OK runs={count}");
	}

	private void ShowRun(Session session, Dictionary<string, string> pairs)
	{
		var device = RequireTarget(session, pairs);
		var runsFolder = Path.Combine(device.Folder, "runs");

		if (!Directory.Exists(runsFolder))
			throw new LabException("unknown-run", $"Device {device.Name} has no runs.");

		string folder = null;

		if (pairs.TryGetValue("run", out var runId))
		{
			folder = Directory.EnumerateDirectories(runsFolder).FirstOrDefault(name => name.EndsWith("-" + runId, StringComparison.Ordinal));
		}
		else if (device.ActiveRun != null)
		{
			folder = device.ActiveRun.Folder;
		}
		else
		{
			folder = Directory.EnumerateDirectories(runsFolder).OrderByDescending(name => name, StringComparer.Ordinal).FirstOrDefault();
		}

		if (folder == null)
			throw new LabException("unknown-run", "No matching run record.");

		var id = Path.GetFileName(folder).Split('-')[^1];

		foreach (var line in File.ReadAllLines(Path.Combine(folder, "run.txt")))
		{
			if (line.Length > 0)
				session.SendLine("# " + line);
		}

		session.SendLine($"OK device={device.Name} run={id}");
	}

	private static Dictionary<string, string> ReadRunRecord(string folder)
	{
		var path = Path.Combine(folder, "run.txt");

		if (!File.Exists(path))
			return null;

		var record = new Dictionary<string, string>(StringComparer.Ordinal);

		foreach (var line in File.ReadAllLines(path))
		{
			var split = line.IndexOf('=');

			if (split > 0)
				record[line[..split]] = line[(split + 1)..];
		}

		return record;
	}

	private void Help(Session session, string topic)
	{
		var lines = new[]
		{
			"version                         tool and protocol versions",
			"clock                           service host local time",
			"select [<selector>|none]        set or show the session target",
			"list devices [state=<s>]        list registered devices",
			"show [device=<sel>]             device metadata (and image, when filed)",
			"register [device] <key>=<value>… [-override|if-missing=true]  register, replace, or reuse a device",
			"clone [device=<sel>] name=<name> [mac=<mac>]  copy a device's configuration and filed image",

			"file image=<path> [manifest=<path>] [device=<sel>]  file an image to a device",
			"file kernel=<path> [device=<sel>]  create and file a system package",
			"stage [device=<sel>|(<a>,<b>)] [image=<path>] [checks=<path>]  stage the instance copy",
			"package [device=<sel>]            create an image package from the filed image",
			"boot-options [device=<sel>] <options…>  set (or clear) boot parameters for lab boots",
			"config [device=<sel>] <key>=<value>…  update device metadata",
			"template [device=<sel>] <name>[,<name>…]  apply device templates",
			"config lab <key>=<value>…       update lab configuration",
			"show lab                        lab configuration",
			"unregister [device=<sel>] | unregister all|virtual|qemu|physical  remove idle devices",
			"enable|disable [device=<sel>]   change device enablement",
			"status                          lab and device states",
			"log [device=<sel>] [run=<id>]   retrieve a run's serial log",
			"prune [dry-run]                 apply run retention",
			"cleanup                         remove unregistered device folders",
			"shutdown                        shut the lab down",
			"power [device=<sel>] on|cycle|status  control or report device power",
			"power [device=<sel>|all] off [<seconds>|none]  power off, arm a countdown, or disarm it",
			"on-disconnect [device=<sel>|all] shutdown|keep  set the runtime disconnect policy",
			"activity [device=<sel>] status=<word> [description=\"<text>\"] | clear  say what the device is being used for",
			"run, wake, send, follow, serial, qmp: not in this build yet (ERR unsupported)",
		};

		foreach (var line in lines)
		{
			if (topic == null || line.StartsWith(topic))
				session.SendLine("# " + line);
		}

		session.SendLine("OK help");
	}

	private static string TextOf(Dictionary<string, string> pairs)
	{
		var builder = new System.Text.StringBuilder();

		foreach (var pair in pairs)
			builder.Append(pair.Key).Append('=').Append(pair.Value).Append('\n');

		return builder.ToString();
	}
}
