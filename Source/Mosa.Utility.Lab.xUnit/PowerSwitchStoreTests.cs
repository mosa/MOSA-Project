// Copyright (c) MOSA Project. Licensed under the New BSD License.

using Xunit;

namespace Mosa.Utility.Lab.xUnit;

public class PowerSwitchStoreTests
{
	[Fact]
	public void RegisterListsAndLoadsDefinitionsCaseInsensitively()
	{
		using var fixture = new Fixture();
		var fields = Fields(("kind", "generic-webhook"), ("url-on", "https://example.test/on"), ("url-off", "http://example.test/off"));

		Assert.True(fixture.Store.Register("Bench Plug", fields));
		Assert.Equal(new[] { "Bench Plug" }, fixture.Store.Names);
		Assert.True(fixture.Store.TryGet("BENCH PLUG", out var definition));
		Assert.Equal("generic-webhook", definition.Kind);
		Assert.Equal("https://example.test/on", definition.UrlOn);
		Assert.Equal("http://example.test/off", definition.UrlOff);
		Assert.Equal("Bench Plug", definition.Name);
		var returnedFields = fixture.Store.GetDefinitionFields("bench plug");
		Assert.Equal(fields.OrderBy(pair => pair.Key), returnedFields.OrderBy(pair => pair.Key));
	}

	[Fact]
	public void IfMissingKeepsExistingDefinitionAndRegistrationOtherwiseReplacesIt()
	{
		using var fixture = new Fixture();
		fixture.Store.Register("bench", Fields(("kind", "generic-webhook"), ("url-on", "https://first.test/on"), ("url-off", "https://first.test/off")));

		Assert.False(fixture.Store.Register("BENCH", Fields(("kind", "generic-webhook"), ("url-on", "https://ignored.test/on"), ("url-off", "https://ignored.test/off")), ifMissing: true));
		Assert.True(fixture.Store.TryGet("bench", out var definition));
		Assert.Equal("https://first.test/on", definition.UrlOn);

		Assert.True(fixture.Store.Register("BENCH", Fields(("kind", "generic-webhook"), ("url-on", "https://second.test/on"), ("url-off", "https://second.test/off"))));
		Assert.True(fixture.Store.TryGet("bench", out definition));
		Assert.Equal("https://second.test/on", definition.UrlOn);
	}

	[Fact]
	public void UpdateMergesFieldsValidatesAndPersistsDefinition()
	{
		using var fixture = new Fixture();
		fixture.Store.Register("shelly", Fields(("kind", "shelly-gen1"), ("address", "switch.example")));

		fixture.Store.Update("SHELLY", Fields(("relay", "2")));

		Assert.True(fixture.Store.TryGet("shelly", out var definition));
		Assert.Equal("switch.example", definition.Address);
		Assert.Equal(2, definition.Relay);
		Assert.Equal("2", fixture.Store.GetDefinitionFields("shelly")["relay"]);
		Assert.Throws<LabException>(() => fixture.Store.Update("shelly", Fields(("relay", "-1"))));
	}

	[Fact]
	public void ExternalModificationIsReloadedAndInvalidStoredFileThrowsBadConfig()
	{
		using var fixture = new Fixture();
		var definitionPath = Path.Combine(fixture.Home.Root, "switches", "mutable.txt");
		File.WriteAllText(definitionPath, "kind=generic-webhook\nurl-on=https://before.test/on\nurl-off=https://before.test/off\n");

		Assert.True(fixture.Store.TryGet("mutable", out var before));
		Assert.Equal("https://before.test/on", before.UrlOn);

		File.WriteAllText(definitionPath, "kind=generic-webhook\nurl-on=https://after.test/on\nurl-off=https://after.test/off\n");
		File.SetLastWriteTimeUtc(definitionPath, DateTime.UtcNow.AddMinutes(1));
		Assert.True(fixture.Store.TryGet("MUTABLE", out var after));
		Assert.Equal("https://after.test/on", after.UrlOn);

		File.WriteAllText(definitionPath, "kind=unknown\n");
		File.SetLastWriteTimeUtc(definitionPath, DateTime.UtcNow.AddMinutes(2));
		var exception = Assert.Throws<LabException>(() => fixture.Store.TryGet("mutable", out _));
		Assert.Equal("bad-config", exception.Code);
		Assert.Contains("mutable", fixture.Store.Names, StringComparer.OrdinalIgnoreCase);
	}

	[Fact]
	public void InvalidStartupDefinitionIsLoggedAndDoesNotHideOtherDefinitions()
	{
		using var fixture = new Fixture(createStore: false);
		Directory.CreateDirectory(Path.Combine(fixture.Home.Root, "switches"));
		File.WriteAllText(Path.Combine(fixture.Home.Root, "switches", "broken.txt"), "kind=generic-webhook\nurl-on=ftp://example.test/on\nurl-off=https://example.test/off\n");
		File.WriteAllText(Path.Combine(fixture.Home.Root, "switches", "good.txt"), "kind=generic-webhook\nurl-on=https://example.test/on\nurl-off=https://example.test/off\n");
		fixture.CreateStore();

		Assert.Equal(new[] { "broken", "good" }, fixture.Store.Names);
		Assert.Equal("bad-config", Assert.Throws<LabException>(() => fixture.Store.TryGet("broken", out _)).Code);
		Assert.Contains(fixture.Log.Tail(100), line => line.Contains("Invalid definition broken"));
	}

	[Fact]
	public void ParseDefinitionValidatesAndMapsPayloadName()
	{
		var definition = PowerSwitchStore.ParseDefinition("home-lights", Fields(("kind", "ha-webhook"), ("address", "home.example"), ("token-on", "on-id"), ("token-off", "off-id"), ("payload-name", "Living Room")));

		Assert.Equal("ha-webhook", definition.Kind);
		Assert.Equal("Living Room", definition.Name);
		Assert.Throws<LabException>(() => PowerSwitchStore.ParseDefinition("home-lights", Fields(("kind", "ha-webhook"), ("address", "home.example"), ("token-on", "on-id"))));
	}

	[Fact]
	public void KindRejectsFieldsThatDoNotApplyAndNameCannotEscapeStoreFolder()
	{
		using var fixture = new Fixture();
		Assert.Throws<LabException>(() => fixture.Store.Register("shelly", Fields(("kind", "shelly-gen1"), ("address", "switch.example"), ("url-on", "https://example.test/on"))));
		Assert.Throws<LabException>(() => fixture.Store.Register("..\\outside", Fields(("kind", "generic-webhook"), ("url-on", "https://example.test/on"), ("url-off", "https://example.test/off"))));
		Assert.Empty(Directory.GetFiles(Path.Combine(fixture.Home.Root, "switches")));
	}

	[Fact]
	public void RemoveDeletesDefinitionAndUnknownRemoveIsFalse()
	{
		using var fixture = new Fixture();
		fixture.Store.Register("remove-me", Fields(("kind", "generic-webhook"), ("url-on", "https://example.test/on"), ("url-off", "https://example.test/off")));

		Assert.True(fixture.Store.Remove("REMOVE-ME"));
		Assert.False(fixture.Store.TryGet("remove-me", out _));
		Assert.False(fixture.Store.Remove("missing"));
		Assert.Empty(fixture.Store.Names);
	}

	private static Dictionary<string, string> Fields(params (string Key, string Value)[] values)
		=> values.ToDictionary(value => value.Key, value => value.Value, StringComparer.Ordinal);

	private sealed class Fixture : IDisposable
	{
		private readonly string path = Path.Combine(Environment.CurrentDirectory, ".MosaPowerSwitchStore-" + Guid.NewGuid().ToString("N"));
		private LabLog log;

		internal LabHome Home { get; }
		internal PowerSwitchStore Store { get; private set; }
		internal LabLog Log => log;

		internal Fixture(bool createStore = true)
		{
			Directory.CreateDirectory(path);
			Home = new LabHome(path);
			log = new LabLog(Home.LogPath);

			if (createStore)
				CreateStore();
		}

		internal void CreateStore()
			=> Store = new PowerSwitchStore(Home, log);

		public void Dispose()
		{
			log.Dispose();
			Directory.Delete(path, true);
		}
	}
}
