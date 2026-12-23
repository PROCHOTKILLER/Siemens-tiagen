using System.Collections.Generic;

namespace TiaGen.Core.Manifest
{
    public sealed class ProjectManifest
    {
        public string SchemaVersion { get; set; } = "1.0";
        public TiaOptions Tia { get; set; } = new TiaOptions();
        public ProjectOptions Project { get; set; } = new ProjectOptions();
        public List<LibraryReference> Libraries { get; set; } = new List<LibraryReference>();
        public HardwareOptions Hardware { get; set; } = new HardwareOptions();
        /// <summary>Single-PLC shorthand (fully compatible with v0.1–v0.7 manifests).</summary>
        public PlcOptions Plc { get; set; }
        /// <summary>Multi-PLC configurations (v0.8.0+). May be used instead of or alongside 'plc'.</summary>
        public List<PlcOptions> Plcs { get; set; } = new List<PlcOptions>();
        /// <summary>HMI target configurations (WinCC Comfort/Advanced HmiTarget & WinCC Unified HmiSoftware, v0.8.0+).</summary>
        public List<HmiOptions> Hmis { get; set; } = new List<HmiOptions>();
    }

    public sealed class TiaOptions
    {
        public int MajorVersion { get; set; } = 17;
        public string Mode { get; set; } = "WithoutUserInterface";
        public bool DisableGlobalSearch { get; set; } = true;
    }

    public sealed class ProjectOptions
    {
        public string Name { get; set; }
        public string TargetDirectory { get; set; }
        /// <summary>CreateNew | CreateOrOverwrite | OpenExisting | RetrieveTemplate</summary>
        public string Mode { get; set; } = "CreateOrOverwrite";
        public string TemplateArchive { get; set; }
        public string Author { get; set; } = "TiaGen";
        public string Comment { get; set; }
        public bool SimulationSupport { get; set; } = true;
        public LanguageOptions Languages { get; set; } = new LanguageOptions();
        public ArchiveOptions Archive { get; set; } = new ArchiveOptions();
    }

    public sealed class LanguageOptions
    {
        public List<string> Active { get; set; } = new List<string> { "en-US" };
        public string Editing { get; set; } = "en-US";
        public string Reference { get; set; } = "en-US";
    }

    public sealed class ArchiveOptions
    {
        public bool Enabled { get; set; } = false;
        public string FileName { get; set; }
        /// <summary>Compressed | DiscardRestorableDataAndCompressed</summary>
        public string Mode { get; set; } = "DiscardRestorableDataAndCompressed";
    }

    public sealed class LibraryReference
    {
        /// <summary>Logical alias referenced by devices/plc imports (e.g. "StdLib"). Reserved: "ProjectLibrary".</summary>
        public string Alias { get; set; }
        /// <summary>Path to global library file (e.g. D:\Libraries\StdLib\StdLib.al17).</summary>
        public string Path { get; set; }
        /// <summary>ReadOnly | ReadWrite</summary>
        public string OpenMode { get; set; } = "ReadOnly";
    }

    public sealed class LibraryMasterCopyRef
    {
        /// <summary>Library alias declared in $.libraries or "ProjectLibrary".</summary>
        public string Library { get; set; }
        /// <summary>Slash-separated path inside MasterCopies (e.g. "Hardware/PLC_1511_Standard").</summary>
        public string Path { get; set; }
    }

    public sealed class HardwareOptions
    {
        /// <summary>OpennessApi | Aml</summary>
        public string Strategy { get; set; } = "OpennessApi";
        /// <summary>Path to CAx / AutomationML (.aml) hardware topology file to import before OpennessApi overlays.</summary>
        public string AmlImportFile { get; set; }
        /// <summary>OverwriteTiaDevice | RetainTiaDevice | MoveToParkingLot</summary>
        public string AmlImportOptions { get; set; } = "OverwriteTiaDevice";
        public List<SubnetSpec> Subnets { get; set; } = new List<SubnetSpec>();
        public List<DeviceSpec> Devices { get; set; } = new List<DeviceSpec>();
        public List<IoSystemSpec> IoSystems { get; set; } = new List<IoSystemSpec>();
    }

    public sealed class SubnetSpec
    {
        public string Name { get; set; }
        public string Type { get; set; } = "System:Subnet.Ethernet";
    }

    public sealed class IoSystemSpec
    {
        /// <summary>PROFINET IO-System name (e.g. "PROFINET IO-System").</summary>
        public string Name { get; set; }
        /// <summary>Optional Ethernet subnet name declared in $.hardware.subnets.</summary>
        public string Subnet { get; set; }
        /// <summary>Controller PLC device name (must expose an IoController interface).</summary>
        public string ControllerDevice { get; set; }
        /// <summary>IO-Devices to attach to this PROFINET IO-System.</summary>
        public List<IoDeviceLinkSpec> IoDevices { get; set; } = new List<IoDeviceLinkSpec>();
    }

    public sealed class IoDeviceLinkSpec
    {
        /// <summary>Target IO-Device name (ET 200SP, SINAMICS, GSDML device, etc.).</summary>
        public string Device { get; set; }
        /// <summary>Optional PROFINET device name override.</summary>
        public string PnDeviceName { get; set; }
        /// <summary>Optional PROFINET device number (1..65535).</summary>
        public int? DeviceNumber { get; set; }
    }

    public sealed class DeviceSpec
    {
        public string Name { get; set; }
        /// <summary>Optional slash-separated DeviceUserGroup folder path (e.g. "Line1/Cabinet_A").</summary>
        public string Group { get; set; }
        public string ItemName { get; set; }
        /// <summary>Catalog OrderNumber TypeIdentifier. Optional when FromMasterCopy is used.</summary>
        public string TypeIdentifier { get; set; }
        /// <summary>Optional: instantiate entire station from a GlobalLibrary/ProjectLibrary MasterCopy.</summary>
        public LibraryMasterCopyRef FromMasterCopy { get; set; }
        public IpConfigSpec Ip { get; set; }
        public DeviceSecuritySpec Security { get; set; }
        public List<ModuleSpec> Modules { get; set; } = new List<ModuleSpec>();
    }

    public sealed class DeviceSecuritySpec
    {
        /// <summary>FullAccess | ReadAccess | HMIAccess | NoAccess | FullAccessIncludingFailsafe</summary>
        /// <summary>Optional toggle for TIA Portal V19+ CPUs (FW V3.1+/V4.7+) to enable legacy access-level protection instead of UMAC.</summary>
        public bool? EnableLegacyAccessControl { get; set; }
        public string AccessLevel { get; set; } = "FullAccess";
        public string FullAccessPassword { get; set; }
        public string ReadAccessPassword { get; set; }
        public string HmiAccessPassword { get; set; }

        /// <summary>Protect | Unprotect | Skip (for S7-1500 FW >= V2.9 / S7-1200 FW >= V4.5)</summary>
        public string MasterSecretMode { get; set; } = "Protect";
        public string MasterSecretPassword { get; set; }

        /// <summary>Optional CPU Display password (removes S7-1500 display warning if set)</summary>
        public string DisplayPassword { get; set; }
    }

    public sealed class IpConfigSpec
    {
        public string Subnet { get; set; }
        public string Address { get; set; }
        public string Mask { get; set; } = "255.255.255.0";
    }

    public sealed class ModuleSpec
    {
        /// <summary>Optional container target: "Rack" (default) or "Cpu" (for S7-1200 Signal Boards).</summary>
        public string Parent { get; set; } = "Rack";
        public int Slot { get; set; }
        public string Name { get; set; }
        public string TypeIdentifier { get; set; }
        public int? StartAddressIn { get; set; }
        public int? ByteLengthIn { get; set; }
        public int? StartAddressOut { get; set; }
        public int? ByteLengthOut { get; set; }
    }

    public sealed class PlcOptions
    {
        public string TargetDevice { get; set; }
        /// <summary>When true (default), compiles this PLC station after applying the manifest.</summary>
        public bool Compile { get; set; } = true;
        public bool CleanupExternalSources { get; set; } = true;
        public List<LibraryImportSpec> LibraryImports { get; set; } = new List<LibraryImportSpec>();
        public List<TagTableSpec> TagTables { get; set; } = new List<TagTableSpec>();
        public List<ExternalSourceSpec> Sources { get; set; } = new List<ExternalSourceSpec>();
        public List<InstanceDbSpec> InstanceDbs { get; set; } = new List<InstanceDbSpec>();
        public List<TechnologyObjectSpec> TechnologyObjects { get; set; } = new List<TechnologyObjectSpec>();
        public List<StartValueOverrideSpec> StartValueOverrides { get; set; } = new List<StartValueOverrideSpec>();
    }

    public sealed class LibraryImportSpec
    {
        /// <summary>Library alias declared in $.libraries or "ProjectLibrary".</summary>
        public string Library { get; set; }
        /// <summary>MasterCopy | Type</summary>
        public string SourceKind { get; set; } = "MasterCopy";
        /// <summary>Slash-separated path inside library MasterCopies or Types (e.g. "01_Drives/FB_DriveControl").</summary>
        public string Path { get; set; }
        public string Version { get; set; } = "latest";
        /// <summary>Udt | TagTable | BlockGroup | Block</summary>
        public string TargetKind { get; set; } = "Block";
        /// <summary>Optional target folder path inside PLC (e.g. "01_Equipment/Drives").</summary>
        public string TargetGroup { get; set; }
        /// <summary>Optional rename after instantiation (applies to MasterCopy items).</summary>
        public string TargetName { get; set; }
        /// <summary>Replace | Skip | Fail</summary>
        public string IfExists { get; set; } = "Replace";
    }

    public sealed class TagTableSpec
    {
        public string Name { get; set; }
        public List<TagSpec> Tags { get; set; } = new List<TagSpec>();
        public List<UserConstantSpec> Constants { get; set; } = new List<UserConstantSpec>();
    }

    public sealed class TagSpec
    {
        public string Name { get; set; }
        public string DataType { get; set; }
        public string Address { get; set; }
        public Dictionary<string, string> Comment { get; set; } = new Dictionary<string, string>();
    }

    public sealed class UserConstantSpec
    {
        public string Name { get; set; }
        public string DataType { get; set; }
        public string Value { get; set; }
    }

    public sealed class ExternalSourceSpec
    {
        /// <summary>Udt | Db | Scl | Awl | Xml | Lad | Ob | XmlOb | LadOb (OB kinds run after InstanceDBs)</summary>
        public string Kind { get; set; }
        public string File { get; set; }
        public string TargetGroup { get; set; }
        public bool KeepOnError { get; set; } = false;
    }

    public sealed class InstanceDbSpec
    {
        public string Name { get; set; }
        public string FbName { get; set; }
        public bool AutoNumber { get; set; } = true;
        public int Number { get; set; } = 1;
        public string TargetGroup { get; set; }
    }


    public sealed class TechnologyObjectSpec
    {
        /// <summary>Name of the Technology Object DB (e.g. "PID_Zone1", "Axis_Conveyor").</summary>
        public string Name { get; set; }
        /// <summary>System library element name (e.g. "PID_Compact", "PID_Temp", "PID_3Step", "TO_SpeedAxis", "TO_PositioningAxis", "TO_SynchronousAxis", "TO_ExternalEncoder").</summary>
        public string Type { get; set; }
        /// <summary>System library element version (e.g. "2.4", "1.2", "6.0").</summary>
        public string Version { get; set; }
        /// <summary>Optional: path to a SimaticML Technology Object .xml file to import via TechnologicalObjects.Import().</summary>
        public string ImportXml { get; set; }
        /// <summary>Optional: instantiate TO from a GlobalLibrary or ProjectLibrary MasterCopy.</summary>
        public LibraryMasterCopyRef FromMasterCopy { get; set; }
        /// <summary>Replace | Skip | Fail (default: Replace)</summary>
        public string IfExists { get; set; } = "Replace";
        public bool? AutoNumber { get; set; }
        public int? Number { get; set; }
        /// <summary>Parameter overrides applied to TechnologicalInstanceDB.Parameters (with fallback to Interface.Members StartValue).</summary>
        public Dictionary<string, object> Parameters { get; set; } = new Dictionary<string, object>();
    }

    public sealed class StartValueOverrideSpec
    {
        public string DbName { get; set; }
        public string MemberPath { get; set; }
        public object Value { get; set; }
    }

    public sealed class HmiOptions
    {
        /// <summary>Target HMI device name declared in hardware.devices (or imported via CAx/AML).</summary>
        public string TargetDevice { get; set; }
        /// <summary>When true (default), compiles this HMI station after applying the manifest. Set false for skeleton HMIs without a start screen.</summary>
        public bool Compile { get; set; } = true;
        /// <summary>Library MasterCopies or Types to instantiate on the HMI (Screens, Templates, Popups, TagTables, Tags, Scripts).</summary>
        public List<HmiLibraryImportSpec> LibraryImports { get; set; } = new List<HmiLibraryImportSpec>();
        /// <summary>SimaticML XML files to import (Connection, TagTable, Tag, Screen, Template, Popup, Script, TextList, Cycle, Graphic).</summary>
        public List<HmiXmlImportSpec> XmlImports { get; set; } = new List<HmiXmlImportSpec>();
        /// <summary>Declarative HMI connections (created natively on WinCC Unified; use xmlImports for WinCC Comfort/Advanced).</summary>
        public List<HmiConnectionSpec> Connections { get; set; } = new List<HmiConnectionSpec>();
        /// <summary>Declarative HMI tag tables and tags (compiled to SimaticML XML on Comfort/Advanced or created natively on Unified).</summary>
        public List<HmiTagTableSpec> TagTables { get; set; } = new List<HmiTagTableSpec>();
        /// <summary>Declarative multilingual HMI text lists (compiled to SimaticML XML on Comfort/Advanced).</summary>
        public List<HmiTextListSpec> TextLists { get; set; } = new List<HmiTextListSpec>();
        /// <summary>Declarative HMI screen templates (compiled to SimaticML Hmi.Screen.ScreenTemplate XML on Comfort/Advanced).</summary>
        public List<HmiScreenSpec> Templates { get; set; } = new List<HmiScreenSpec>();
        /// <summary>Declarative HMI popup screens (compiled to SimaticML Hmi.Screen.ScreenPopup XML on Comfort/Advanced).</summary>
        public List<HmiScreenSpec> Popups { get; set; } = new List<HmiScreenSpec>();
        /// <summary>Declarative HMI screens (compiled to SimaticML Hmi.Screen.Screen XML on Comfort/Advanced).</summary>
        public List<HmiScreenSpec> Screens { get; set; } = new List<HmiScreenSpec>();
    }

    public sealed class HmiLibraryImportSpec
    {
        /// <summary>Library alias declared in $.libraries or "ProjectLibrary".</summary>
        public string Library { get; set; }
        /// <summary>MasterCopy | Type</summary>
        public string SourceKind { get; set; } = "MasterCopy";
        /// <summary>Slash-separated path inside library MasterCopies or Types.</summary>
        public string Path { get; set; }
        public string Version { get; set; } = "latest";
        /// <summary>TagTable | Tag | Screen | Template | Popup | Script</summary>
        public string TargetKind { get; set; } = "Screen";
        /// <summary>Optional subfolder path inside HMI (e.g. "01_Process/Motors").</summary>
        public string TargetFolder { get; set; }
        /// <summary>Optional rename after instantiation (MasterCopy items).</summary>
        public string TargetName { get; set; }
        /// <summary>Replace | Skip | Fail</summary>
        public string IfExists { get; set; } = "Replace";
    }

    public sealed class HmiXmlImportSpec
    {
        /// <summary>Connection | TagTable | Tag | Screen | Template | Popup | Script | TextList | Cycle | Graphic</summary>
        public string Kind { get; set; }
        /// <summary>Path to SimaticML HMI .xml file (relative to manifest directory or absolute).</summary>
        public string File { get; set; }
        /// <summary>Optional subfolder path inside HMI (applies to TagTable, Tag, Screen, Template, Popup, Script).</summary>
        public string TargetFolder { get; set; }
    }

    public sealed class HmiConnectionSpec
    {
        public string Name { get; set; }
        /// <summary>e.g. "SIMATIC S7 1500" / "SIMATIC S7 1200"</summary>
        public string CommunicationDriver { get; set; } = "SIMATIC S7 1500";
        /// <summary>Partner PLC device or station name.</summary>
        public string Partner { get; set; }
        public string Station { get; set; }
        public string Node { get; set; }
        public bool Disabled { get; set; } = false;
        public string Comment { get; set; }
    }

    public sealed class HmiTagTableSpec
    {
        public string Name { get; set; }
        /// <summary>Optional subfolder path inside HMI Tags (e.g. "01_Process").</summary>
        public string TargetFolder { get; set; }
        public List<HmiTagSpec> Tags { get; set; } = new List<HmiTagSpec>();
    }

    public sealed class HmiTagSpec
    {
        public string Name { get; set; }
        /// <summary>HMI data type (Bool, Int, UInt, DInt, UDInt, Real, LReal, Byte, Word, DWord, String, WString).</summary>
        public string DataType { get; set; } = "Bool";
        /// <summary>Optional HMI connection name. Leave empty for an internal HMI tag.</summary>
        public string Connection { get; set; }
        /// <summary>Optional symbolic PLC tag path (e.g. "DB_Process.Run" or "Motor_Start").</summary>
        public string PlcTag { get; set; }
        /// <summary>Optional absolute PLC address when not using symbolic PlcTag.</summary>
        public string Address { get; set; }
        /// <summary>Acquisition cycle for external tags (e.g. "1 s", "500 ms", "100 ms").</summary>
        public string AcquisitionCycle { get; set; } = "1 s";
        /// <summary>CyclicOnUse | CyclicContinuous | OnDemand</summary>
        public string AcquisitionMode { get; set; } = "CyclicOnUse";
        /// <summary>Optional string length (for String / WString tags).</summary>
        public int? Length { get; set; }
        public string StartValue { get; set; }
        public Dictionary<string, string> Comment { get; set; } = new Dictionary<string, string>();
    }

    public sealed class HmiTextListSpec
    {
        public string Name { get; set; }
        /// <summary>Decimal | Binary | BitNumber</summary>
        public string ListRange { get; set; } = "Decimal";
        public Dictionary<string, string> Comment { get; set; } = new Dictionary<string, string>();
        public List<HmiTextListEntrySpec> Entries { get; set; } = new List<HmiTextListEntrySpec>();
    }

    public sealed class HmiTextListEntrySpec
    {
        public int From { get; set; }
        /// <summary>Optional upper bound. When omitted or equal to From, EntryType is SingleValue; otherwise Range.</summary>
        public int? To { get; set; }
        public bool DefaultEntry { get; set; } = false;
        public Dictionary<string, string> Text { get; set; } = new Dictionary<string, string>();
    }

    public sealed class HmiScreenSpec
    {
        public string Name { get; set; }
        /// <summary>Optional screen number (applies to Screen; ignored for Template/Popup).</summary>
        public int? Number { get; set; }
        /// <summary>Optional subfolder path inside HMI Screens / Templates / Popups (e.g. "01_Main").</summary>
        public string TargetFolder { get; set; }
        /// <summary>Optional HMI template name linked to this screen (e.g. "Template_Main").</summary>
        public string Template { get; set; }
        public int Width { get; set; } = 800;
        public int Height { get; set; } = 480;
        public string BackColor { get; set; } = "182, 182, 182";
        public string GridColor { get; set; } = "0, 0, 0";
        public List<HmiScreenItemSpec> Items { get; set; } = new List<HmiScreenItemSpec>();
    }

    public sealed class HmiScreenItemSpec
    {
        /// <summary>TextField | Rectangle | Button | IOField | SymbolicIOField | Switch</summary>
        public string Kind { get; set; } = "TextField";
        public string Name { get; set; }
        public int Left { get; set; }
        public int Top { get; set; }
        public int Width { get; set; } = 200;
        public int Height { get; set; } = 32;
        public string BackColor { get; set; }
        public string ForeColor { get; set; }
        public string BorderColor { get; set; }
        public int? BorderWidth { get; set; }
        public int? CornerRadius { get; set; }
        public string FontFamily { get; set; } = "Tahoma";
        public int? FontSize { get; set; }
        /// <summary>Regular | Bold | Italic</summary>
        public string FontStyle { get; set; }
        /// <summary>Left | Center | Right</summary>
        public string HorizontalAlignment { get; set; }
        /// <summary>Top | Middle | Bottom</summary>
        public string VerticalAlignment { get; set; }
        /// <summary>Display text (TextField Text, or Button/Switch TextOff).</summary>
        public Dictionary<string, string> Text { get; set; } = new Dictionary<string, string>();
        /// <summary>Optional pressed/ON text for Button or Switch (TextOn).</summary>
        public Dictionary<string, string> TextOn { get; set; } = new Dictionary<string, string>();

        // Dynamic bindings (IOField, SymbolicIOField, Switch)
        /// <summary>HMI tag name bound to ProcessValue.</summary>
        public string Tag { get; set; }
        /// <summary>IOField/SymbolicIOField mode: Input | Output | InOutput (default InOutput for IOField/SymbolicIOField).</summary>
        public string Mode { get; set; }
        /// <summary>IOField format pattern (e.g. "999", "s999.9", "999.9", "99").</summary>
        public string FormatPattern { get; set; }
        /// <summary>IOField DataFormat: Decimal | String | Hexadecimal | Binary.</summary>
        public string DataFormat { get; set; }
        /// <summary>Optional IOField engineering unit suffix (e.g. "°C", "%", "bar", "Hz").</summary>
        public string Unit { get; set; }
        /// <summary>Optional decimal point shift for IOField.</summary>
        public int? ShiftDecimalPoint { get; set; }
        /// <summary>HMI TextList name bound to SymbolicIOField.</summary>
        public string TextList { get; set; }
        /// <summary>Number of visible dropdown items for SymbolicIOField (default 4).</summary>
        public int? CountVisibleItems { get; set; }
        /// <summary>Optional appearance animation (background/foreground color based on tag value range).</summary>
        public HmiAppearanceAnimationSpec Appearance { get; set; }
        /// <summary>Optional HMI events (Click, Press, Release, SwitchOn, SwitchOff, InputFinished).</summary>
        public List<HmiEventSpec> Events { get; set; } = new List<HmiEventSpec>();
    }

    public sealed class HmiAppearanceAnimationSpec
    {
        /// <summary>HMI tag name monitored by the appearance animation.</summary>
        public string Tag { get; set; }
        public List<HmiAppearanceRangeSpec> Ranges { get; set; } = new List<HmiAppearanceRangeSpec>();
    }

    public sealed class HmiAppearanceRangeSpec
    {
        public int From { get; set; }
        public int To { get; set; }
        public string BackColor { get; set; } = "0, 255, 0";
        public string ForeColor { get; set; } = "0, 0, 0";
        /// <summary>No | Standard</summary>
        public string Flashing { get; set; } = "No";
    }

    public sealed class HmiEventSpec
    {
        /// <summary>Click | Press | Release | SwitchOn | SwitchOff | InputFinished</summary>
        public string Event { get; set; } = "Click";
        public List<HmiActionSpec> Actions { get; set; } = new List<HmiActionSpec>();
    }

    public sealed class HmiActionSpec
    {
        /// <summary>ActivateScreen | ShowPopupScreen | ClosePopup | SetBit | ResetBit | InvertBit | SetTag | IncreaseTag | DecreaseTag</summary>
        public string Function { get; set; }
        /// <summary>Target screen name, popup name (or "self" for ClosePopup), or HMI tag name.</summary>
        public string Target { get; set; }
        /// <summary>Popup X coordinate (for ShowPopupScreen).</summary>
        public int X { get; set; }
        /// <summary>Popup Y coordinate (for ShowPopupScreen).</summary>
        public int Y { get; set; }
        /// <summary>Popup display mode: -1 (Toggle), 0 (Off/Close), 1 (On/Open). Default -1 for ShowPopupScreen, 0 for ClosePopup.</summary>
        public int? DisplayMode { get; set; }
        /// <summary>Numeric or string value for SetTag / IncreaseTag / DecreaseTag.</summary>
        public string Value { get; set; }
        /// <summary>Optional focus object number for ActivateScreen (default 0).</summary>
        public int ObjectNumber { get; set; }
    }
}
