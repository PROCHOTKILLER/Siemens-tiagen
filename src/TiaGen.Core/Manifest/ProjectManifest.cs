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
        public PlcOptions Plc { get; set; } = new PlcOptions();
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
}
