namespace ModbusLab.Models;
public sealed class UiState
{
    public int MainSplitterDistance { get; set; } = 292;
    public int MemorySplitterDistance { get; set; } = 520;
    public string SelectedTab { get; set; } = "Memory";
    public int MemoryStartAddress { get; set; }
    public int MemoryEndAddress { get; set; } = 49;
    public double WindowLeft { get; set; }
    public double WindowTop { get; set; }
    public double WindowWidth { get; set; } = 1280;
    public double WindowHeight { get; set; } = 760;
    public bool WindowMaximized { get; set; }
    public double LogBytesWindowLeft { get; set; }
    public double LogBytesWindowTop { get; set; }
    public double LogBytesWindowWidth { get; set; } = 620;
    public double LogBytesWindowHeight { get; set; } = 520;
    public bool LogBytesWindowPlacementSaved { get; set; }
    public double ReactionEditorWindowLeft { get; set; }
    public double ReactionEditorWindowTop { get; set; }
    public double ReactionEditorWindowWidth { get; set; } = 760;
    public double ReactionEditorWindowHeight { get; set; } = 720;
    public bool ReactionEditorWindowPlacementSaved { get; set; }
    public double SimulationEditorWindowLeft { get; set; }
    public double SimulationEditorWindowTop { get; set; }
    public double SimulationEditorWindowWidth { get; set; } = 940;
    public double SimulationEditorWindowHeight { get; set; } = 700;
    public bool SimulationEditorWindowPlacementSaved { get; set; }
    public double FaultEditorWindowLeft { get; set; }
    public double FaultEditorWindowTop { get; set; }
    public double FaultEditorWindowWidth { get; set; } = 660;
    public double FaultEditorWindowHeight { get; set; } = 620;
    public bool FaultEditorWindowPlacementSaved { get; set; }
    public Dictionary<string, Dictionary<string, int>> GridColumnWidths { get; set; } = [];
    public Dictionary<string, Dictionary<string, string>> GridColumnLayouts { get; set; } = [];
    public Dictionary<string, List<string>> GridHiddenColumns { get; set; } = [];
    public Dictionary<string, int> GridFrozenColumnCounts { get; set; } = [];
}

