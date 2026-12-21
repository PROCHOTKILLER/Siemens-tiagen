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
        public string Alias { get; set; }
        public string Path { get; set; }
        public string OpenMode { get; set; } = "ReadOnly";
    }

    public sealed class HardwareOptions
    {
        /// <summary>OpennessApi | Aml</summary>
        public string Strategy { get; set; } = "OpennessApi";
        public string AmlImportFile { get; set; }
        public List<SubnetSpec> Subnets { get; set; } = new List<SubnetSpec>();
        public List<DeviceSpec> Devices { get; set; } = new List<DeviceSpec>();
    }

    public sealed class SubnetSpec
    {
        public string Name { get; set; }
        public string Type { get; set; } = "System:Subnet.Ethernet";
    }

    public sealed class DeviceSpec
    {
        public string Name { get; set; }
        public string ItemName { get; set; }
        public string TypeIdentifier { get; set; }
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
        public List<TagTableSpec> TagTables { get; set; } = new List<TagTableSpec>();
        public List<ExternalSourceSpec> Sources { get; set; } = new List<ExternalSourceSpec>();
        public List<InstanceDbSpec> InstanceDbs { get; set; } = new List<InstanceDbSpec>();
        public List<StartValueOverrideSpec> StartValueOverrides { get; set; } = new List<StartValueOverrideSpec>();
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
        /// <summary>Udt | Db | Scl | Awl | Ob (generated after InstanceDBs)</summary>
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

    public sealed class StartValueOverrideSpec
    {
        public string DbName { get; set; }
        public string MemberPath { get; set; }
        public object Value { get; set; }
    }
}
