// Copyright (c) MOSA Project. Licensed under the New BSD License.

using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using Mosa.Compiler.Common;
using Mosa.Compiler.Framework;
using Mosa.Compiler.Framework.CompilerStages;
using Mosa.Compiler.Framework.Stages;
using Mosa.Compiler.Framework.Stages.Diagnostic;
using Mosa.Compiler.MosaTypeSystem;
using Mosa.Compiler.MosaTypeSystem.CLR;
using Mosa.Compiler.Platforms;
using Mosa.Tool.Explorer.Common;
using Mosa.Tool.Explorer.Common.CompilerStage;
using Mosa.Tool.Explorer.Common.Stages;
using Mosa.Utility.Configuration;
using static Mosa.Utility.Configuration.MosaSettings;

namespace Mosa.Tool.Explorer;

public partial class MainForm : Form
{
	#region Classes

	protected class CounterEntry
	{
		public CounterEntry(string name, int counter)
		{
			Name = name;
			Value = counter;
		}

		//[Browsable(false)]
		public string Name { get; set; }

		public int Value { get; set; }
	}

	#endregion Classes

	private readonly object _statusLock = new object();
	private readonly BindingList<CounterEntry> CompilerCounters = new BindingList<CounterEntry>();
	private readonly CompilerInformation CompilerInformation = new CompilerInformation();
	private readonly BindingList<CounterEntry> MethodCounters = new BindingList<CounterEntry>();
	private readonly MethodStore MethodStore = new MethodStore();
	private readonly HashSet<string> DisabledTransformList = new HashSet<string>(StringComparer.Ordinal);

	private MosaSettings MosaSettings = new MosaSettings();

	private MosaCompiler Compiler = null;
	private int CompletedMethods = 0;
	private string CurrentLogSection = string.Empty;

	private MosaMethod CurrentMethod = null;
	private MethodInformation CurrentMethodInformation = null;

	private string Status = null;
	private int TotalMethods = 0;
	private int TransformStep = 0;
	private TypeSystemTree TypeSystemTree;

	private Stopwatch Stopwatch = new Stopwatch();

	private bool GraphvizFound = false;

	public MainForm()
	{
		InitializeComponent();

		//cbPlatform.SelectedIndex = 0;

		gridMethodCounters.DataSource = MethodCounters;
		gridMethodCounters.Columns[0].Width = 370;
		gridMethodCounters.Columns[1].Width = 80;
		gridMethodCounters.Columns[1].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;

		gridCompilerCounters.DataSource = CompilerCounters;
		gridCompilerCounters.Columns[0].Width = 370;
		gridCompilerCounters.Columns[1].Width = 80;
		gridCompilerCounters.Columns[1].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;

		ClearAll();

		RegisterPlatforms();

		CreateAppRegistryKey();
		PopulateDisabledTranformList();

		Stopwatch.Restart();
	}

	protected void CreateAppRegistryKey()
	{
		var software = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(WindowsRegistry.Software, Microsoft.Win32.RegistryKeyPermissionCheck.ReadWriteSubTree);
		software.CreateSubKey(WindowsRegistry.MosaApp);
	}

	public void ClearAllLogs()
	{
		CompilerInformation.ClearAllLogs();

		ClearSectionDropDown();

		cbCompilerSections.SelectedIndex = 0;
	}

	public int? GetMethodTraceLevel(MosaMethod method)
	{
		return method == CurrentMethod ? 10 : -1;
	}

	public void LoadArguments(string[] args)
	{
		MosaSettings.SetDefaultSettings();
		MosaSettings.LoadAppLocations();
		MosaSettings.LoadArguments(args);
		MosaSettings.NormalizeSettings();

		if (MosaSettings.SourceFiles == null || MosaSettings.SourceFiles.Count == 0)
		{
			if (MosaSettings.Platform == "%DEFAULT%")
			{
				MosaSettings.Platform = "%REGISTRY%";
			}
		}

		MosaSettings.ResolveDefaults();

		if (MosaSettings.SourceFiles == null || MosaSettings.SourceFiles.Count == 0)
		{
			RestoreLastOpenedFile(MosaSettings.Platform);
		}

		SetRequiredSettings();

		GraphvizFound = File.Exists(MosaSettings.GraphvizApp);

		UpdateDisplay();
	}

	public void LoadAssembly()
	{
		ClearAll();

		UpdateSettings();

		var compilerHooks = CreateCompilerHook();

		Compiler = new MosaCompiler(MosaSettings, compilerHooks, new ClrModuleLoader(), new ClrTypeResolver());

		Compiler.Load();

		CreateTree();

		SetStatus("Assemblies Loaded!");
	}

	public CompilerHooks.NotifyTraceLogHandler NotifyMethodInstructionTrace(MosaMethod method)
	{
		if (method != CurrentMethod)
			return null;

		return NotifyMethodInstructionTraceResponse;
	}

	protected void CreateTree()
	{
		if (Compiler == null)
			return;

		if (Compiler.TypeSystem == null || Compiler.TypeLayout == null)
		{
			TypeSystemTree = null;
			treeView.Nodes.Clear();
			return;
		}

		var include = GetIncluded(tbFilter.Text, out MosaUnit selected);

		TypeSystemTree = new TypeSystemTree(treeView, Compiler.TypeSystem, Compiler.TypeLayout, showSizes.Checked, include);

		Select(selected);
	}

	protected HashSet<MosaUnit> GetIncluded(string value, out MosaUnit selected)
	{
		selected = null;

		value = value.Trim();

		if (string.IsNullOrWhiteSpace(value))
			return null;

		if (value.Length < 1)
			return null;

		var include = new HashSet<MosaUnit>();

		MosaUnit typeSelected = null;
		MosaUnit methodSelected = null;

		foreach (var type in Compiler.TypeSystem.AllTypes)
		{
			bool typeIncluded = false;

			var typeMatch = type.FullName.Contains(value);

			if (typeMatch)
			{
				include.Add(type);
				include.AddIfNew(type.Module);

				if (typeSelected == null)
					typeSelected = type;
			}

			foreach (var method in type.Methods)
			{
				bool methodMatch = method.FullName.Contains(value);

				if (typeMatch || methodMatch)
				{
					include.Add(method);
					include.AddIfNew(type);
					include.AddIfNew(type.Module);

					if (methodMatch && methodSelected == null)
						methodSelected = method;
				}
			}

			foreach (var property in type.Properties)
			{
				if (typeIncluded || property.FullName.Contains(value))
				{
					include.Add(property);
					include.AddIfNew(type);
					include.AddIfNew(type.Module);
				}
			}
		}

		selected = methodSelected ?? typeSelected;

		return include;
	}

	protected void Select(MosaUnit selected)
	{
		if (selected == null)
			return;

		foreach (TreeNode node in treeView.Nodes)
		{
			if (Select(node, selected))
				return;
		}
	}

	protected bool Select(TreeNode node, MosaUnit selected)
	{
		if (node == null)
			return false;

		if (node.Tag != null)
		{
			if (node.Tag == selected)
			{
				treeView.SelectedNode = node;
				node.EnsureVisible();
				return true;
			}
		}

		foreach (TreeNode children in node.Nodes)
		{
			if (Select(children, selected))
				return true;
		}

		return false;
	}

	protected void UpdateTree()
	{
		if (TypeSystemTree == null)
		{
			CreateTree();
		}
		else
		{
			TypeSystemTree.Update();
		}
	}

	private static string CreateText(List<string> list)
	{
		if (list == null)
			return string.Empty;

		var result = new StringBuilder();

		lock (list)
		{
			foreach (var l in list)
			{
				result.AppendLine(l);
			}
		}

		return result.ToString();
	}

	private static CounterEntry ExtractCounterData(string line)
	{
		var index = line.IndexOf(':');
		var name = line.Substring(0, index).Trim();
		var value = int.Parse(line.Substring(index + 1).Trim());
		var entry = new CounterEntry(name, value);
		return entry;
	}

	private static List<string> ExtractLabels(List<InstructionRecord> records)
	{
		if (records == null)
			return null;

		var labels = new List<string>();

		foreach (var record in records)
		{
			if (record.IsStartBlock)
			{
				labels.Add(record.BlockLabel);
			}
		}

		return labels;
	}

	private static void RegisterPlatforms()
	{
		PlatformRegistrations.Register();
	}

	private void btnFirst_Click(object sender, EventArgs e)
	{
		SetTranformationStep(0);
	}

	private void btnLast_Click(object sender, EventArgs e)
	{
		SetTranformationStep(int.MaxValue);
	}

	private void btnNext_Click(object sender, EventArgs e)
	{
		SetTranformationStep(TransformStep + 1);
	}

	private void btnPrevious_Click(object sender, EventArgs e)
	{
		SetTranformationStep(TransformStep - 1);
	}

	private void cbCompilerSections_SelectedIndexChanged(object sender, EventArgs e)
	{
		var formatted = cbCompilerSections.SelectedItem as string;

		CurrentLogSection = formatted.Substring(formatted.IndexOf(' ') + 1);

		CompilerInformation.DirtyLog = true;

		RefreshCompilerLog();
	}

	private void cbDebugStages_SelectedIndexChanged(object sender, EventArgs e)
	{
		UpdateDebugResults();
	}

	private void cbDisableAllOptimizations_Click(object sender, EventArgs e)
	{
		ToggleOptimization(false);
	}

	private void cbEnableAllOptimizations_Click(object sender, EventArgs e)
	{
		ToggleOptimization(true);
	}

	private void cbInstructionLabels_SelectedIndexChanged(object sender, EventArgs e)
	{
		UpdateInstructions();
	}

	private void cbInstructionStages_SelectedIndexChanged(object sender, EventArgs e)
	{
		var previousItemLabel = cbInstructionLabels.SelectedItem;

		UpdateInstructionLabels();

		if (previousItemLabel != null && cbInstructionLabels.Items.Contains(previousItemLabel))
			cbInstructionLabels.SelectedItem = previousItemLabel;
		else
			cbInstructionLabels.SelectedIndex = 0;

		cbInstructionLabels_SelectedIndexChanged(null, null);
	}

	private void cbPlatform_SelectedIndexChanged(object sender, EventArgs e)
	{
		ClearAll();

		MosaSettings.SetRegistry(WindowsRegistry.ExplorerPlatform, cbPlatform.Text);
		RestoreLastOpenedFile(cbPlatform.Text);
	}

	private void cbTransformLabels_SelectedIndexChanged(object sender, EventArgs e)
	{
		UpdateTransforms();
	}

	private void cbTransformStages_SelectedIndexChanged(object sender, EventArgs e)
	{
		var previousItemLabel = cbTransformLabels.SelectedItem;

		UpdateTransformLabels();

		if (previousItemLabel != null && cbTransformLabels.Items.Contains(previousItemLabel))
			cbTransformLabels.SelectedItem = previousItemLabel;
		else
			cbTransformLabels.SelectedIndex = 0;

		SetTranformationStep(0);

		cbTransformLabels_SelectedIndexChanged(null, null);

		PopulateTransformList();
	}

	private void ClearAll()
	{
		Compiler = null;
		TypeSystemTree = null;

		treeView.Nodes.Clear();
		tbInstructions.Text = string.Empty;
		tbDebugResult.Text = string.Empty;
		MethodStore.Clear();
		MethodCounters.Clear();
		CompilerCounters.Clear();

		ClearAllLogs();
	}

	private void ClearSectionDropDown()
	{
		cbCompilerSections.Items.Clear();

		CompilerInformation.DirtyLogSections = true;
		CompilerInformation.DirtyLog = true;

		RefreshCompilerSelectionDropDown();
		RefreshCompilerLog();
	}

	private void CompileAll()
	{
		if (Compiler == null)
			return;

		if (MosaSettings.EmitBinary && !Directory.Exists(MosaSettings.DefaultFolder))
		{
			Directory.CreateDirectory(MosaSettings.DefaultFolder);
		}

		CompilerInformation.Stopwatch.Restart();

		Compiler.ScheduleAll();

		PopulateDisabledTranformList();

		toolStrip1.Enabled = false;

		ThreadPool.QueueUserWorkItem(state =>
		{
			try
			{
				Compiler.Compile();
			}
			finally
			{
				OnCompileCompleted();
			}
		});
	}

	private void CompileCompleted()
	{
		toolStrip1.Enabled = true;

		SetStatus("Compiled!");

		CompilerInformation.SortLog("Counters");

		UpdateTree();
	}

	private CompilerHooks CreateCompilerHook()
	{
		var compilerHooks = new CompilerHooks
		{
			ExtendCompilerPipeline = ExtendCompilerPipeline,
			ExtendMethodCompilerPipeline = ExtendMethodCompilerPipeline,

			NotifyProgress = NotifyProgress,
			NotifyEvent = NotifyEvent,
			NotifyTraceLog = NotifyTraceLog,
			NotifyMethodCompiled = NotifyMethodCompiled,
			NotifyMethodInstructionTrace = NotifyMethodInstructionTrace,
			NotifyMethodTranformTrace = NotifyMethodTranformTrace,
			GetMethodTraceLevel = GetMethodTraceLevel,
			IsTransformDisabled = IsTransformDisabled,
		};

		return compilerHooks;
	}

	private bool IsTransformDisabled(string stageName, string transformName)
	{
		var filter = tbTransformStage.Text;

		if (!string.IsNullOrEmpty(filter) && !string.Equals(stageName, filter, StringComparison.Ordinal))
			return false;

		return DisabledTransformList.Contains(transformName);
	}

	private void PopulateDisabledTranformList()
	{
		DisabledTransformList.Clear();

		var lines = tbDisabledTransforms.Lines;

		foreach (var line in lines)
		{
			var text = line.Trim();

			if (text.Length == 0)
				continue;

			if (text.StartsWith("#", StringComparison.Ordinal) || text.StartsWith("//", StringComparison.Ordinal))
				continue;

			if (text.Contains('|'))
				text = text.Split('|')[1].Trim();

			text = text.Replace("\"", string.Empty).Replace(",", string.Empty).Trim('\t').Trim();

			if (text.Length == 0)
				continue;

			DisabledTransformList.Add(text);
		}
	}

	private void DumpAllMethodStagesToolStripMenuItem_Click(object sender, EventArgs e)
	{
		var method = CurrentMethod;

		if (method == null)
			return;

		if (folderBrowserDialog1.ShowDialog() == DialogResult.OK)
		{
			var path = folderBrowserDialog1.SelectedPath;

			cbInstructionStages.SelectedIndex = 0;

			while (true)
			{
				cbInstructionStages_SelectedIndexChanged(null, null);

				var stage = GetCurrentInstructionStage().Replace("\\", " - ").Replace("/", " - ");
				var result = tbInstructions.Text.Replace("\n", "\r\n");

				File.WriteAllText(Path.Combine(path, stage + "-stage.txt"), result);

				if (cbInstructionStages.Items.Count == cbInstructionStages.SelectedIndex + 1)
					break;

				cbInstructionStages.SelectedIndex++;
			}

			cbDebugStages.SelectedIndex = 0;

			while (true)
			{
				cbDebugStages_SelectedIndexChanged(null, null);

				var stage = GetCurrentDebugStage().Replace("\\", " - ").Replace("/", " - ");
				var result = tbDebugResult.Text.Replace("\n", "\r\n");

				File.WriteAllText(Path.Combine(path, stage + "-debug.txt"), result);

				if (cbDebugStages.Items.Count == cbDebugStages.SelectedIndex + 1)
					break;

				cbDebugStages.SelectedIndex++;
			}
		}
	}

	private void ExtendCompilerPipeline(Pipeline<BaseCompilerStage> pipeline)
	{
		pipeline.InsertAfterFirst<TypeInitializerStage>(
			new ExplorerMethodCompileTimeStage()
		);
	}

	private void ExtendMethodCompilerPipeline(Pipeline<BaseMethodCompilerStage> pipeline, MosaSettings mosaSettings)
	{
		pipeline.Add(new DisassemblyStage());
		pipeline.Add(new DebugInfoStage());

		pipeline.InsertAfterLast<FastBlockOrderingStage>(new LoopAnalysisStage());
		pipeline.InsertAfterLast<FastBlockOrderingStage>(new DominanceAnalysisStage());

		if (cbEnableDebugDiagnostic.Checked)
		{
			for (int i = 1; i < pipeline.Count; i += 2)
			{
				pipeline.Insert(i, new ControlFlowGraphStage());
			}
		}
		else
		{
			if (MosaSettings.InlineMethods || MosaSettings.InlineExplicit)
			{
				pipeline.InsertBefore<InlineStage>(new ControlFlowGraphStage());
				pipeline.InsertAfterLast<InlineStage>(new ControlFlowGraphStage());
			}

			if (MosaSettings.SSA)
			{
				pipeline.InsertBefore<EnterSSAStage>(new DominanceAnalysisStage());
				pipeline.InsertBefore<EnterSSAStage>(new ControlFlowGraphStage());
			}

			pipeline.InsertAfterLast<FastBlockOrderingStage>(new ControlFlowGraphStage());
			pipeline.Add(new ControlFlowGraphStage());
		}
	}

	private List<string> GetCurrentDebugLines()
	{
		if (CurrentMethodInformation == null)
			return null;

		var stage = GetCurrentDebugStage();

		return CurrentMethodInformation.DebugLogs[stage];
	}

	private string GetCurrentDebugStage()
	{
		return cbDebugStages.SelectedItem.ToString();
	}

	private string GetCurrentInstructionLabel()
	{
		return cbInstructionLabels.SelectedItem as string;
	}

	private List<InstructionRecord> GetCurrentInstructionLines()
	{
		if (CurrentMethodInformation == null)
			return null;

		var stage = GetCurrentInstructionStage();

		return CurrentMethodInformation.InstructionLogs[stage];
	}

	private string GetCurrentInstructionStage()
	{
		return cbInstructionStages.SelectedItem.ToString();
	}

	private MosaMethod GetCurrentMethod()
	{
		var node = treeView.SelectedNode;

		return node == null ? null : node.Tag as MosaMethod;
	}

	private Common.MethodInformation GetCurrentMethodData()
	{
		var method = CurrentMethod;

		if (method == null)
			return null;

		var methodData = MethodStore.GetMethodData(method, false);

		return methodData;
	}

	private string GetCurrentTransformLabel()
	{
		return cbTransformLabels.SelectedItem as string;
	}

	private List<InstructionRecord> GetCurrentTransformRecords()
	{
		if (CurrentMethodInformation == null)
			return null;

		var stage = GetCurrentTransformStage();

		var logs = CurrentMethodInformation.TransformLogs[stage];

		logs.TryGetValue(TransformStep, out var log);

		return log;
	}

	private int GetTransformMaxSteps()
	{
		if (CurrentMethodInformation == null)
			return 0;

		var stage = GetCurrentTransformStage();

		var logs = CurrentMethodInformation.TransformLogs[stage];

		return logs.Count;
	}

	private string GetCurrentTransformStage()
	{
		return cbTransformStages.SelectedItem.ToString();
	}

	private void Main_Load(object sender, EventArgs e)
	{
		Text = "MOSA Explorer v" + CompilerVersion.VersionString;

		SetStatus("Ready!");

		if (MosaSettings.SourceFiles != null && MosaSettings.SourceFiles.Count != 0)
		{
			var filename = Path.GetFullPath(MosaSettings.SourceFiles[0]);

			openFileDialog.FileName = filename;

			if (!UpdateSettings(filename))
				return;

			LoadAssembly();

			if (MosaSettings.ExplorerStart)
			{
				CompileAll();
			}
		}
	}

	private void NodeSelected()
	{
		if (Compiler == null)
			return;

		tbInstructions.Text = string.Empty;

		var method = CurrentMethod;

		if (method == null)
			return;

		CompilerInformation.Stopwatch.Reset();

		PopulateDisabledTranformList();

		Compiler.CompileSingleMethod(method);
	}

	private void NotifyEvent(CompilerEvent compilerEvent, string message, int threadID)
	{
		if (compilerEvent == CompilerEvent.Diagnostic && !MosaSettings.Diagnostic)
			return;

		if (compilerEvent != CompilerEvent.Counter)
		{
			var status = CompilerHooks.GetStandardNotifyEventStatus(compilerEvent, message);

			lock (_statusLock)
			{
				Status = status;
			}
		}

		SubmitTraceEvent(compilerEvent, message, threadID);

		if (CurrentMethodInformation == null)
			CurrentMethodInformation = GetCurrentMethodData();
	}

	private void NotifyMethodCompiled(MosaMethod method)
	{
		if (method == CurrentMethod)
		{
			Invoke((MethodInvoker)(() => UpdateMethodInformation(method)));
		}
	}

	private void NotifyMethodInstructionTraceResponse(TraceLog traceLog)
	{
		MethodStore.SetInstructionTraceInformation(traceLog.Method, traceLog.Stage, traceLog.Lines, traceLog.Version);
	}

	private CompilerHooks.NotifyTraceLogHandler NotifyMethodTranformTrace(MosaMethod method)
	{
		if (method != CurrentMethod)
			return null;

		return NotifyMethodTransformTraceResponse;
	}

	private void NotifyMethodTransformTraceResponse(TraceLog traceLog)
	{
		MethodStore.SetTransformTraceInformation(traceLog.Method, traceLog.Stage, traceLog.Lines, traceLog.Version, traceLog.Step);
	}

	private void NotifyProgress(int totalMethods, int completedMethods)
	{
		TotalMethods = totalMethods;
		CompletedMethods = completedMethods;
	}

	private void NotifyTraceLog(TraceLog traceLog)
	{
		if (traceLog.Type == TraceType.MethodDebug)
		{
			if (traceLog.Lines.Count == 0)
				return;

			var stagesection = traceLog.Stage;

			if (traceLog.Section != null)
				stagesection = $"{stagesection}-{traceLog.Section}";

			MethodStore.SetDebugStageInformation(traceLog.Method, stagesection, traceLog.Lines, traceLog.Version);
		}
		else if (traceLog.Type == TraceType.MethodCounters)
		{
			MethodStore.SetMethodCounterInformation(traceLog.Method, traceLog.Lines, traceLog.Version);
		}
		else if (traceLog.Type == TraceType.MethodInstructions)
		{
			NotifyMethodInstructionTraceResponse(traceLog);
		}
		else if (traceLog.Type == TraceType.GlobalDebug)
		{
			CompilerInformation.UpdateLog(traceLog.Section, traceLog.Lines, traceLog.Section == CurrentLogSection);
		}
	}

	private void NowToolStripMenuItem_Click(object sender, EventArgs e)
	{
		CompileAll();
	}

	private void OnCompileCompleted() => Invoke((MethodInvoker)(() => CompileCompleted()));

	private static string GetLastOpenedRegistryKey(string platform)
	{
		return $"{WindowsRegistry.LastOpened}_{platform.ToLowerInvariant()}";
	}

	private void RestoreLastOpenedFile(string platform)
	{
		var lastOpened = MosaSettings.GetRegistry(GetLastOpenedRegistryKey(platform), MosaSettings.GetRegistry(WindowsRegistry.LastOpened, null));
		openFileDialog.FileName = lastOpened;
	}

	private void OpenFileWithDialog()
	{
		RestoreLastOpenedFile(cbPlatform.Text);

		if (openFileDialog.ShowDialog() == DialogResult.OK)
		{
			OpenFile();

			MosaSettings.SetRegistry(GetLastOpenedRegistryKey(cbPlatform.Text), openFileDialog.FileName);
		}
	}

	private void OpenFile()
	{
		UpdateSettings();

		if (!UpdateSettings(openFileDialog.FileName))
			return;

		LoadAssembly();
	}

	private void OpenToolStripMenuItem_Click(object sender, EventArgs e)
	{
		OpenFileWithDialog();
	}

	private void QuitToolStripMenuItem_Click(object sender, EventArgs e)
	{
		Application.Exit();
	}

	private void RefreshCompilerLog()
	{
		if (!CompilerInformation.DirtyLog)
			return;

		if (tabControl.SelectedTab == tabLogs)
		{
			tbCompilerLogs.Text = CreateText(CompilerInformation.GetLog(CurrentLogSection));
		}

		if (tabControl.SelectedTab == tabCompilerCounters)
		{
			UpdateCompilerCounters();
		}

		CompilerInformation.DirtyLog = false;
	}

	private void RefreshCompilerSelectionDropDown()
	{
		if (!CompilerInformation.DirtyLogSections)
			return;

		CompilerInformation.DirtyLogSections = false;

		lock (CompilerInformation.Logs)
		{
			for (int i = cbCompilerSections.Items.Count; i < CompilerInformation.LogSections.Count; i++)
			{
				var formatted = $"[{i}] {CompilerInformation.LogSections[i]}";

				cbCompilerSections.Items.Add(formatted);
			}
		}
	}

	private void RefreshStatus()
	{
		lock (_statusLock)
		{
			if (Status == null)
				return;

			SetStatus(Status);
			Status = null;
		}
	}

	private void SetRequiredSettings()
	{
		MosaSettings.TraceLevel = 10;
		MosaSettings.EmulatorSerial = "none";
		MosaSettings.LauncherExit = false;
	}

	private void SetStatus(string status)
	{
		toolStripStatusLabel.Text = $"{CompilerInformation.Stopwatch.Elapsed.TotalSeconds:00.00} | {status}";
	}

	private void SetTranformationStep(int step)
	{
		if (step <= 0)
			step = 0;

		int max = GetTransformMaxSteps();

		if (step > max - 1)
			step = max - 1;

		TransformStep = step;

		lbSteps.Text = $"{TransformStep} / {max - 1}";

		UpdateTransforms();
	}

	private void ShowSizes_Click(object sender, EventArgs e)
	{
		CreateTree();
	}

	private void showSizesToolStripMenuItem_Click(object sender, EventArgs e)
	{
		CreateTree();
	}

	private void SubmitTraceEvent(CompilerEvent compilerEvent, string message, int threadID)
	{
		CompilerInformation.AddTraceEvent(compilerEvent, message, threadID);
	}

	private void tabControl_SelectedIndexChanged(object sender, EventArgs e)
	{
		CompilerInformation.DirtyLog = true;

		RefreshCompilerLog();
	}

	private void tbCompilerCounterFilter_TextChanged(object sender, EventArgs e)
	{
		UpdateCompilerCounters();
	}

	private void tbFilter_TextChanged(object sender, EventArgs e)
	{
		CreateTree();

		MosaSettings.SetRegistry(WindowsRegistry.ExplorerFilter, tbFilter.Text);
	}

	private void tbMethodCounterFilter_TextChanged(object sender, EventArgs e)
	{
		UpdateMethodCounters();
	}

	private void timer1_Tick(object sender, EventArgs e)
	{
		UpdateProgressBar();
		RefreshCompilerSelectionDropDown();
		RefreshCompilerLog();
		RefreshStatus();
	}

	private void ToggleOptimization(bool state)
	{
		cbEnableSSA.Checked = state;
		cbEnableBasicOptimizations.Checked = state;
		cbEnableValueNumbering.Checked = state;
		cbEnableSparseConditionalConstantPropagation.Checked = state;
		cbEnableBinaryCodeGeneration.Checked = state;
		cbEnableInline.Checked = state;
		cbInlineExplicit.Checked = state;
		cbEnableLongExpansion.Checked = state;
		cbEnableTwoPassOptimizations.Checked = state;
		cbEnableBitTracker.Checked = state;
		cbEnableLoopRangeTracker.Checked = state;
		cbEnableLoopStrengthReduction.Checked = state;
		cbLoopInvariantCodeMotion.Checked = state;
		cbPlatformOptimizations.Checked = state;
		cbEnableDevirtualization.Checked = state;
		cbEnableCodeSizeReduction.Checked = false;
	}

	private void ToolStripButton1_Click(object sender, EventArgs e)
	{
		OpenFileWithDialog();
	}

	private void ToolStripButton4_Click(object sender, EventArgs e)
	{
		CompileAll();
	}

	private void TreeView_AfterSelect(object sender, TreeViewEventArgs e)
	{
		CurrentMethod = GetCurrentMethod();
		CurrentMethodInformation = GetCurrentMethodData();
		NodeSelected();
	}

	private void treeView_BeforeSelect(object sender, TreeViewCancelEventArgs e)
	{
		CurrentMethod = GetCurrentMethod();
		CurrentMethodInformation = GetCurrentMethodData();
	}

	private void treeView_NodeMouseDoubleClick(object sender, TreeNodeMouseClickEventArgs e)
	{
		NodeSelected();
	}

	private void UpdateCompilerCounters()
	{
		CompilerCounters.Clear();

		var lines = CompilerInformation.GetLog("Counters");

		if (lines == null)
			return;

		var filter = tbCompilerCounterFilter.Text;

		foreach (var line in lines)
		{
			if (!line.Contains(filter))
				continue;

			var entry = ExtractCounterData(line);

			CompilerCounters.Add(entry);
		}

		tbCompilerCounters.Text = CreateText(lines);
	}

	private void UpdateDebugResults()
	{
		tbDebugResult.Text = string.Empty;

		var lines = GetCurrentDebugLines();

		if (lines == null)
			return;

		tbDebugResult.Text = CreateText(lines);

		UpdateGraphviz();
	}

	private void UpdateDebugStages()
	{
		cbDebugStages.Items.Clear();

		if (CurrentMethodInformation == null)
			return;

		foreach (string stage in CurrentMethodInformation.OrderedDebugStageNames)
		{
			cbDebugStages.Items.Add(stage);
		}

		if (cbDebugStages.Items.Count > 0)
		{
			cbDebugStages.SelectedIndex = 0;
		}
	}

	private void UpdateDisplay()
	{
		cbEnableInline.Checked = MosaSettings.InlineMethods;
		cbEnableSSA.Checked = MosaSettings.SSA;
		cbEnableBasicOptimizations.Checked = MosaSettings.BasicOptimizations;
		cbEnableSparseConditionalConstantPropagation.Checked = MosaSettings.SparseConditionalConstantPropagation;
		cbEnableDevirtualization.Checked = MosaSettings.Devirtualization;
		cbInlineExplicit.Checked = MosaSettings.InlineExplicit;
		cbPlatformOptimizations.Checked = MosaSettings.PlatformOptimizations;
		cbEnableLongExpansion.Checked = MosaSettings.LongExpansion;
		cbEnableTwoPassOptimizations.Checked = MosaSettings.TwoPassOptimization;
		cbLoopInvariantCodeMotion.Checked = MosaSettings.LoopInvariantCodeMotion;
		cbEnableValueNumbering.Checked = MosaSettings.ValueNumbering;
		cbEnableBitTracker.Checked = MosaSettings.BitTracker;
		cbEnableLoopRangeTracker.Checked = MosaSettings.LoopRangeTracker;
		cbEnableLoopStrengthReduction.Checked = MosaSettings.LoopStrengthReduction;
		cbEnableBinaryCodeGeneration.Checked = MosaSettings.EmitBinary;
		cbEnableMethodScanner.Checked = MosaSettings.MethodScanner;
		cbEnableMultithreading.Checked = MosaSettings.Multithreading;
		tbFilter.Text = MosaSettings.ExplorerFilter; ;
		cbEnableCodeSizeReduction.Checked = MosaSettings.ReduceCodeSize;
		cbEnableCheckMode.Checked = MosaSettings.CheckMode;
		cbEnableStatistics.Checked = MosaSettings.Statistics;
		cbIncludeFuzzyTests.Checked = MosaSettings.UnitTestFuzzy;

		cbPlatform.SelectedIndex = MosaSettings.Platform.ToLowerInvariant() switch
		{
			"x86" => 0,
			"x64" => 1,
			"arm32" => 2,
			//"arm64" => 3,
			_ => cbPlatform.SelectedIndex
		};

		cbGraphviz.Checked = GraphvizFound;
		cbGraphviz.Enabled = GraphvizFound;
	}

	private void UpdateInstructionLabels()
	{
		var records = GetCurrentInstructionLines();

		cbInstructionLabels.Items.Clear();
		cbInstructionLabels.Items.Add("All");

		var labels = ExtractLabels(records);

		if (labels != null)
		{
			cbInstructionLabels.Items.AddRange(labels.ToArray());
		}
	}

	private void UpdateInstructions()
	{
		tbInstructions.Text = string.Empty;

		if (CurrentMethod == null)
			return;

		var records = GetCurrentInstructionLines();
		var label = GetCurrentInstructionLabel();

		SetStatus(CurrentMethod.FullName);

		if (records == null)
			return;

		if (string.IsNullOrWhiteSpace(label) || label == "All")
			label = string.Empty;

		tbInstructions.Text = FormatInstruction.Format(records, label, !cbShowOperandTypes.Checked, cbRemoveIRNop.Checked, cbLineBetweenBlocks.Checked, cbHideEmptyBlocks.Checked);
	}

	private void UpdateInstructionStages()
	{
		cbInstructionStages.Items.Clear();

		if (CurrentMethodInformation == null)
			return;

		foreach (var stage in CurrentMethodInformation.OrderedStageNames)
		{
			cbInstructionStages.Items.Add(stage);
		}

		cbInstructionStages.SelectedIndex = cbInstructionStages.Items.Count == 0 ? -1 : 0;
	}

	private void UpdateMethodCounters()
	{
		tbMethodCounters.Text = string.Empty;

		if (CurrentMethodInformation == null)
			return;

		tbMethodCounters.Text = CreateText(CurrentMethodInformation.MethodCounters);

		MethodCounters.Clear();

		var filter = tbCounterFilter.Text;

		foreach (var line in CurrentMethodInformation.MethodCounters)
		{
			if (!line.Contains(filter))
				continue;

			var entry = ExtractCounterData(line);

			MethodCounters.Add(entry);
		}
	}

	private void UpdateMethodInformation(MosaMethod method)
	{
		UpdateInstructionStages();
		UpdateDebugStages();
		UpdateMethodCounters();
		UpdateTransformStages();
	}

	private void UpdateProgressBar()
	{
		toolStripProgressBar1.Maximum = TotalMethods;
		toolStripProgressBar1.Value = CompletedMethods;
	}

	private void UpdateSettings()
	{
		MosaSettings.MethodScanner = cbEnableMethodScanner.Checked;
		MosaSettings.EmitBinary = cbEnableBinaryCodeGeneration.Checked;
		MosaSettings.Platform = cbPlatform.Text;
		MosaSettings.Multithreading = cbEnableMultithreading.Checked;
		MosaSettings.SSA = cbEnableSSA.Checked;
		MosaSettings.BasicOptimizations = cbEnableBasicOptimizations.Checked;
		MosaSettings.ValueNumbering = cbEnableValueNumbering.Checked;
		MosaSettings.SparseConditionalConstantPropagation = cbEnableSparseConditionalConstantPropagation.Checked;
		MosaSettings.Devirtualization = cbEnableDevirtualization.Checked;
		MosaSettings.BitTracker = cbEnableBitTracker.Checked;
		MosaSettings.LoopRangeTracker = cbEnableLoopRangeTracker.Checked;
		MosaSettings.LoopStrengthReduction = cbEnableLoopStrengthReduction.Checked;
		MosaSettings.LoopInvariantCodeMotion = cbLoopInvariantCodeMotion.Checked;
		MosaSettings.LongExpansion = cbEnableLongExpansion.Checked;
		MosaSettings.TwoPassOptimization = cbEnableTwoPassOptimizations.Checked;
		MosaSettings.PlatformOptimizations = cbPlatformOptimizations.Checked;
		MosaSettings.InlineMethods = cbEnableInline.Checked;
		MosaSettings.InlineExplicit = cbInlineExplicit.Checked;
		MosaSettings.ReduceCodeSize = cbEnableCodeSizeReduction.Checked;
		MosaSettings.CheckMode = cbEnableCheckMode.Checked;
		MosaSettings.Statistics = cbEnableStatistics.Checked;
		MosaSettings.UnitTestFuzzy = cbIncludeFuzzyTests.Checked;
		MosaSettings.TraceLevel = 10;
		//MosaSettings.InlineMaximum = 12;
		//MosaSettings.InlineAggressiveMaximum = 24;
		MosaSettings.MultibootVersion = "v2";
	}

	private bool UpdateSettings(string filename)
	{
		var fuzzyAssembly = MosaSettings.UnitTestFuzzy ? FuzzyTestAssembly.Find(filename) : null;
		if (MosaSettings.UnitTestFuzzy && fuzzyAssembly == null)
		{
			SetStatus(FuzzyTestAssembly.MissingMessage);
			MessageBox.Show(this, FuzzyTestAssembly.MissingMessage, "MOSA Explorer", MessageBoxButtons.OK, MessageBoxIcon.Error);
			return false;
		}

		// Source Files
		MosaSettings.ClearSourceFiles();
		MosaSettings.AddSourceFile(filename);
		if (fuzzyAssembly != null && !string.Equals(Path.GetFullPath(filename), fuzzyAssembly, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
			MosaSettings.AddSourceFile(fuzzyAssembly);

		// Search Paths
		MosaSettings.ClearSearchPaths();
		MosaSettings.AddSearchPath(Path.GetDirectoryName(filename));

		MosaSettings.ResolveFileAndPathSettings();
		MosaSettings.AddStandardPlugs();
		MosaSettings.ExpandSearchPaths();
		return true;
	}

	private void UpdateTransformLabels()
	{
		var records = GetCurrentTransformRecords();

		cbTransformLabels.Items.Clear();
		cbTransformLabels.Items.Add("All");

		var labels = ExtractLabels(records);

		if (labels != null)
		{
			cbTransformLabels.Items.AddRange(labels.ToArray());
		}
	}

	private void UpdateTransforms()
	{
		tbTransforms.Text = string.Empty;

		if (CurrentMethod == null)
			return;

		var records = GetCurrentTransformRecords();
		var label = GetCurrentTransformLabel();

		if (records == null)
			return;

		if (string.IsNullOrWhiteSpace(label) || label == "All")
			label = string.Empty;

		tbTransforms.Text = FormatInstruction.Format(records, label, !cbShowOperandTypes.Checked, cbRemoveIRNop.Checked, cbLineBetweenBlocks.Checked, cbHideEmptyBlocks.Checked);
	}

	private void UpdateTransformStages()
	{
		cbTransformStages.Items.Clear();

		if (CurrentMethodInformation == null)
			return;

		foreach (var stage in CurrentMethodInformation.OrderedTransformStageNames)
		{
			cbTransformStages.Items.Add(stage);
		}

		if (cbTransformStages.Items.Count > 0)
		{
			cbTransformStages.SelectedIndex = 0;
		}
	}

	private void btnSaveA_Click(object sender, EventArgs e)
	{
		File.WriteAllText(Path.Combine(MosaSettings.TemporaryFolder, "A.txt"), tbInstructions.Text);
	}

	private void btnSaveB_Click(object sender, EventArgs e)
	{
		File.WriteAllText(Path.Combine(MosaSettings.TemporaryFolder, "B.txt"), tbInstructions.Text);
	}

	private void DisplayCheckStateChanged(object sender, EventArgs e)
	{
		UpdateInstructions();
		UpdateTransforms();
	}

	private void tsbRefresh_Click(object sender, EventArgs e)
	{
		if (File.Exists(openFileDialog.FileName))
		{
			OpenFile();
		}
	}

	private bool DisplayGraphviz()
	{
		panel1.Controls.Clear();

		if (!GraphvizFound)
			return false;

		if (!cbGraphviz.Checked)
			return false;

		if (!tbDebugResult.Text.Contains("digraph blocks"))
			return false;

		var dot = Path.GetRandomFileName();
		var bmp = Path.GetRandomFileName();

		try
		{
			File.WriteAllText(dot, tbDebugResult.Text);

			var process = new Process();

			process.StartInfo.FileName = MosaSettings.GraphvizApp;
			process.StartInfo.Arguments = $"dot -Tbmp -o \"{bmp}\" \"{dot}\"";
			process.StartInfo.CreateNoWindow = true;

			process.Start();
			process.WaitForExit();

			var file = File.ReadAllBytes(bmp);

			using var stream = new MemoryStream(file);
			var bitmap = new Bitmap(stream);

			var picture = new PictureBox();
			panel1.Controls.Add(picture);

			picture.Size = bitmap.Size;
			picture.SizeMode = PictureBoxSizeMode.AutoSize;
			picture.Image = bitmap;
			picture.BorderStyle = BorderStyle.None;
			picture.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom | AnchorStyles.Top;

			panel1.AutoScrollMinSize = bitmap.Size;
		}
		finally
		{
			File.Delete(dot);
			File.Delete(bmp);
		}

		return true;
	}

	private void UpdateGraphviz()
	{
		var graphviz = DisplayGraphviz();

		panel1.Visible = graphviz;
		tbDebugResult.Visible = !graphviz;
	}

	private void cbGraphviz_CheckedChanged(object sender, EventArgs e)
	{
		UpdateGraphviz();
	}

	private void PopulateTransformList()
	{
		dataGridView1.DataSource = null;

		if (CurrentMethodInformation == null)
			return;

		var stage = GetCurrentTransformStage();

		if (!CurrentMethodInformation.DebugLogs.ContainsKey(stage))
			return;

		var debug = CurrentMethodInformation.DebugLogs[stage];

		var list = TransformListBuilder.BuildTransformList(debug);
		dataGridView1.DataSource = list;
		dataGridView1.AutoResizeColumns();
	}

	private void dataGridView1_SelectionChanged(object sender, EventArgs e)
	{
		if (dataGridView1.CurrentCell == null)
			return;

		var entry = dataGridView1.CurrentCell.OwningRow.DataBoundItem as TransformEntry;

		if (cbSetBlock.Checked && !string.IsNullOrEmpty(entry.Block))
		{
			cbTransformLabels.SelectedItem = entry.Block;
		}

		SetTranformationStep(entry.ID);
	}

	private void cbSetBlock_CheckedChanged(object sender, EventArgs e)
	{
		dataGridView1_SelectionChanged(sender, e);
	}

	private void button2_Click(object sender, EventArgs e)
	{
		File.WriteAllText(Path.Combine(MosaSettings.TemporaryFolder, "1.txt"), tbTransforms.Text);
	}

	private void button1_Click(object sender, EventArgs e)
	{
		File.WriteAllText(Path.Combine(MosaSettings.TemporaryFolder, "2.txt"), tbTransforms.Text);
	}
}
