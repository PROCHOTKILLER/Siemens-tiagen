using System;
using System.Collections.Generic;

namespace TiaGen.Core.Schema
{
    /// <summary>
    /// Embedded JSON Schema Draft-07 definitions for manifests, declarative LAD blocks,
    /// and incremental apply patches (always available even in portable single-file builds).
    /// </summary>
    public static class SchemaLibrary
    {
        public static readonly IReadOnlyList<string> SupportedKinds = new[] { "manifest", "lad", "patch" };

        public static string GetSchemaJson(string kind)
        {
            string k = string.IsNullOrWhiteSpace(kind) ? "manifest" : kind.Trim().ToLowerInvariant();
            switch (k)
            {
                case "manifest":
                    return ManifestSchemaJson;
                case "lad":
                    return LadSchemaJson;
                case "patch":
                case "apply-patch":
                    return ApplyPatchSchemaJson;
                default:
                    throw new ArgumentException($"Unknown schema kind '{kind}'. Allowed: manifest, lad, patch.");
            }
        }

        public static string GetDefaultFileName(string kind)
        {
            string k = string.IsNullOrWhiteSpace(kind) ? "manifest" : kind.Trim().ToLowerInvariant();
            switch (k)
            {
                case "manifest": return "manifest.schema.json";
                case "lad": return "lad.schema.json";
                case "patch":
                case "apply-patch": return "apply-patch.schema.json";
                default:
                    throw new ArgumentException($"Unknown schema kind '{kind}'. Allowed: manifest, lad, patch.");
            }
        }

        public static readonly string ManifestSchemaJson = @"{
  ""$schema"": ""http://json-schema.org/draft-07/schema#"",
  ""$id"": ""https://github.com/PROCHOTKILLER/Siemens-tiagen/schemas/manifest.schema.json"",
  ""title"": ""TiaGen Project Manifest (v1.0)"",
  ""type"": ""object"",
  ""required"": [
    ""project""
  ],
  ""properties"": {
    ""$schema"": {
      ""type"": ""string""
    },
    ""schemaVersion"": {
      ""type"": ""string"",
      ""default"": ""1.0""
    },
    ""tia"": {
      ""type"": ""object"",
      ""properties"": {
        ""majorVersion"": {
          ""type"": ""integer"",
          ""minimum"": 17,
          ""maximum"": 20,
          ""default"": 17
        },
        ""mode"": {
          ""type"": ""string"",
          ""enum"": [
            ""WithoutUserInterface"",
            ""WithUserInterface""
          ],
          ""default"": ""WithoutUserInterface""
        },
        ""disableGlobalSearch"": {
          ""type"": ""boolean"",
          ""default"": true
        }
      }
    },
    ""project"": {
      ""type"": ""object"",
      ""required"": [
        ""name"",
        ""targetDirectory""
      ],
      ""properties"": {
        ""name"": {
          ""type"": ""string"",
          ""pattern"": ""^[A-Za-z_][A-Za-z0-9_\\- ]{0,127}$""
        },
        ""targetDirectory"": {
          ""type"": ""string"",
          ""minLength"": 1
        },
        ""mode"": {
          ""type"": ""string"",
          ""enum"": [
            ""CreateOrOverwrite"",
            ""CreateNew"",
            ""OpenExisting"",
            ""RetrieveTemplate""
          ],
          ""default"": ""CreateOrOverwrite""
        },
        ""templateArchive"": {
          ""type"": ""string""
        },
        ""author"": {
          ""type"": ""string""
        },
        ""simulationSupport"": {
          ""type"": ""boolean"",
          ""default"": true
        },
        ""languages"": {
          ""type"": ""object"",
          ""properties"": {
            ""active"": {
              ""type"": ""array"",
              ""items"": {
                ""type"": ""string""
              },
              ""minItems"": 1
            },
            ""editing"": {
              ""type"": ""string""
            },
            ""reference"": {
              ""type"": ""string""
            }
          }
        },
        ""archive"": {
          ""type"": ""object"",
          ""properties"": {
            ""enabled"": {
              ""type"": ""boolean"",
              ""default"": false
            },
            ""fileName"": {
              ""type"": ""string""
            },
            ""mode"": {
              ""type"": ""string"",
              ""enum"": [
                ""DiscardRestorableDataAndCompressed"",
                ""Compressed""
              ]
            }
          }
        }
      }
    },
    ""libraries"": {
      ""type"": ""array"",
      ""items"": {
        ""type"": ""object"",
        ""required"": [
          ""alias"",
          ""path""
        ],
        ""properties"": {
          ""alias"": {
            ""type"": ""string""
          },
          ""path"": {
            ""type"": ""string""
          },
          ""openMode"": {
            ""type"": ""string"",
            ""enum"": [
              ""ReadOnly"",
              ""ReadWrite""
            ],
            ""default"": ""ReadOnly""
          }
        }
      }
    },
    ""hardware"": {
      ""type"": ""object"",
      ""properties"": {
        ""strategy"": {
          ""type"": ""string"",
          ""enum"": [
            ""OpennessApi"",
            ""Aml""
          ],
          ""default"": ""OpennessApi""
        },
        ""amlImportFile"": {
          ""type"": ""string""
        },
        ""amlImportOptions"": {
          ""type"": ""string"",
          ""enum"": [
            ""OverwriteTiaDevice"",
            ""RetainTiaDevice"",
            ""MoveToParkingLot""
          ]
        },
        ""subnets"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object"",
            ""required"": [
              ""name""
            ],
            ""properties"": {
              ""name"": {
                ""type"": ""string""
              },
              ""type"": {
                ""type"": ""string"",
                ""default"": ""System:Subnet.Ethernet""
              }
            }
          }
        },
        ""devices"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object"",
            ""required"": [
              ""name""
            ],
            ""properties"": {
              ""name"": {
                ""type"": ""string""
              },
              ""group"": {
                ""type"": ""string"",
                ""description"": ""Slash-separated DeviceUserGroup path (e.g. 'Line1/Controllers').""
              },
              ""itemName"": {
                ""type"": ""string""
              },
              ""typeIdentifier"": {
                ""type"": ""string""
              },
              ""fromMasterCopy"": {
                ""type"": ""object"",
                ""required"": [
                  ""library"",
                  ""path""
                ],
                ""properties"": {
                  ""library"": {
                    ""type"": ""string""
                  },
                  ""path"": {
                    ""type"": ""string""
                  }
                }
              },
              ""ip"": {
                ""type"": ""object"",
                ""properties"": {
                  ""subnet"": {
                    ""type"": ""string""
                  },
                  ""address"": {
                    ""type"": ""string""
                  },
                  ""mask"": {
                    ""type"": ""string""
                  },
                  ""router"": {
                    ""type"": ""string""
                  }
                }
              },
              ""security"": {
                ""type"": ""object"",
                ""properties"": {
                  ""accessLevel"": {
                    ""type"": ""string""
                  },
                  ""fullAccessPassword"": {
                    ""type"": ""string""
                  },
                  ""masterSecretMode"": {
                    ""type"": ""string""
                  },
                  ""masterSecretPassword"": {
                    ""type"": ""string""
                  }
                }
              },
              ""modules"": {
                ""type"": ""array"",
                ""items"": {
                  ""type"": ""object""
                }
              }
            }
          }
        },
        ""ioSystems"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        }
      }
    },
    ""plc"": {
      ""$ref"": ""#/definitions/plcOptions""
    },
    ""plcs"": {
      ""type"": ""array"",
      ""items"": {
        ""$ref"": ""#/definitions/plcOptions""
      }
    },
    ""hmis"": {
      ""type"": ""array"",
      ""items"": {
        ""$ref"": ""#/definitions/hmiOptions""
      }
    }
  },
  ""definitions"": {
    ""plcOptions"": {
      ""type"": ""object"",
      ""properties"": {
        ""targetDevice"": {
          ""type"": ""string""
        },
        ""compile"": {
          ""type"": ""boolean"",
          ""default"": true
        },
        ""cleanupExternalSources"": {
          ""type"": ""boolean"",
          ""default"": true
        },
        ""libraryImports"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""tagTables"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""sources"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object"",
            ""required"": [
              ""file""
            ],
            ""properties"": {
              ""kind"": {
                ""type"": ""string""
              },
              ""file"": {
                ""type"": ""string""
              },
              ""targetGroup"": {
                ""type"": ""string""
              },
              ""keepOnError"": {
                ""type"": ""boolean"",
                ""default"": false
              }
            }
          }
        },
        ""instanceDbs"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""technologyObjects"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object"",
            ""required"": [
              ""name""
            ],
            ""properties"": {
              ""name"": {
                ""type"": ""string""
              },
              ""type"": {
                ""type"": ""string""
              },
              ""version"": {
                ""type"": ""string""
              },
              ""importXml"": {
                ""type"": ""string""
              },
              ""ifExists"": {
                ""type"": ""string"",
                ""enum"": [
                  ""Replace"",
                  ""Skip"",
                  ""Fail"",
                  ""Update""
                ],
                ""default"": ""Replace""
              },
              ""autoNumber"": {
                ""type"": ""boolean""
              },
              ""number"": {
                ""type"": ""integer"",
                ""minimum"": 1
              },
              ""parameters"": {
                ""type"": ""object""
              }
            }
          }
        },
        ""startValueOverrides"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object"",
            ""required"": [
              ""dbName"",
              ""memberPath"",
              ""value""
            ],
            ""properties"": {
              ""dbName"": {
                ""type"": ""string""
              },
              ""memberPath"": {
                ""type"": ""string""
              },
              ""value"": {}
            }
          }
        }
      }
    },
    ""hmiOptions"": {
      ""type"": ""object"",
      ""required"": [
        ""targetDevice""
      ],
      ""properties"": {
        ""targetDevice"": {
          ""type"": ""string""
        },
        ""compile"": {
          ""type"": ""boolean"",
          ""default"": true
        },
        ""libraryImports"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""xmlImports"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object"",
            ""required"": [
              ""kind"",
              ""file""
            ],
            ""properties"": {
              ""kind"": {
                ""type"": ""string"",
                ""enum"": [
                  ""Cycle"",
                  ""Connection"",
                  ""TextList"",
                  ""Graphic"",
                  ""GraphicList"",
                  ""TagTable"",
                  ""Tag"",
                  ""Template"",
                  ""Popup"",
                  ""Slidein"",
                  ""Screen"",
                  ""Script""
                ]
              },
              ""file"": {
                ""type"": ""string""
              },
              ""targetFolder"": {
                ""type"": ""string""
              }
            }
          }
        },
        ""connections"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""tagTables"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""textLists"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""screens"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""templates"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""popups"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        }
      }
    }
  }
}
";

        public static readonly string LadSchemaJson = @"{
  ""$schema"": ""http://json-schema.org/draft-07/schema#"",
  ""$id"": ""https://github.com/PROCHOTKILLER/Siemens-tiagen/schemas/lad.schema.json"",
  ""title"": ""TiaGen Declarative LAD Block Specification (v1.0)"",
  ""type"": ""object"",
  ""required"": [
    ""blockType"",
    ""name"",
    ""networks""
  ],
  ""properties"": {
    ""$schema"": {
      ""type"": ""string""
    },
    ""blockType"": {
      ""type"": ""string"",
      ""enum"": [
        ""FC"",
        ""FB"",
        ""OB""
      ]
    },
    ""name"": {
      ""type"": ""string"",
      ""minLength"": 1
    },
    ""number"": {
      ""type"": ""integer"",
      ""minimum"": 1
    },
    ""autoNumber"": {
      ""type"": ""boolean"",
      ""default"": true
    },
    ""optimizedAccess"": {
      ""type"": ""boolean"",
      ""default"": true
    },
    ""title"": {
      ""type"": ""object"",
      ""additionalProperties"": {
        ""type"": ""string""
      }
    },
    ""comment"": {
      ""type"": ""object"",
      ""additionalProperties"": {
        ""type"": ""string""
      }
    },
    ""interface"": {
      ""type"": ""object"",
      ""properties"": {
        ""input"": {
          ""$ref"": ""#/definitions/memberList""
        },
        ""output"": {
          ""$ref"": ""#/definitions/memberList""
        },
        ""inOut"": {
          ""$ref"": ""#/definitions/memberList""
        },
        ""static"": {
          ""$ref"": ""#/definitions/memberList""
        },
        ""temp"": {
          ""$ref"": ""#/definitions/memberList""
        },
        ""constant"": {
          ""$ref"": ""#/definitions/memberList""
        },
        ""returnType"": {
          ""type"": ""string""
        }
      }
    },
    ""networks"": {
      ""type"": ""array"",
      ""minItems"": 1,
      ""items"": {
        ""type"": ""object"",
        ""required"": [
          ""elements""
        ],
        ""properties"": {
          ""title"": {
            ""type"": ""object"",
            ""additionalProperties"": {
              ""type"": ""string""
            }
          },
          ""comment"": {
            ""type"": ""object"",
            ""additionalProperties"": {
              ""type"": ""string""
            }
          },
          ""elements"": {
            ""type"": ""array"",
            ""minItems"": 1,
            ""items"": {
              ""$ref"": ""#/definitions/ladElement""
            }
          }
        }
      }
    },
    ""secondaryType"": {
      ""type"": ""string"",
      ""enum"": [
        ""ProgramCycle"",
        ""Startup"",
        ""CyclicInterrupt""
      ],
      ""default"": ""ProgramCycle""
    },
    ""cyclicTimeUs"": {
      ""type"": ""integer"",
      ""minimum"": 500,
      ""description"": ""Cycle time in microseconds for CyclicInterrupt OBs (e.g. 100000 = 100 ms). Written after the import where TIA Portal allows it; otherwise build and apply report a warning.""
    },
    ""phaseOffsetUs"": {
      ""type"": ""integer"",
      ""minimum"": 0,
      ""description"": ""Phase offset in microseconds for CyclicInterrupt OBs. Handled like cyclicTimeUs.""
    }
  },
  ""definitions"": {
    ""memberList"": {
      ""type"": ""array"",
      ""items"": {
        ""type"": ""object"",
        ""required"": [
          ""name"",
          ""dataType""
        ],
        ""properties"": {
          ""name"": {
            ""type"": ""string""
          },
          ""dataType"": {
            ""type"": ""string""
          },
          ""startValue"": {
            ""type"": ""string""
          },
          ""comment"": {
            ""type"": ""object"",
            ""additionalProperties"": {
              ""type"": ""string""
            }
          }
        }
      }
    },
    ""ladElement"": {
      ""type"": ""object"",
      ""required"": [
        ""type""
      ],
      ""properties"": {
        ""type"": {
          ""type"": ""string"",
          ""enum"": [
            ""NO"",
            ""NC"",
            ""Coil"",
            ""Set"",
            ""Reset"",
            ""PContact"",
            ""NContact"",
            ""PTrig"",
            ""NTrig"",
            ""Or"",
            ""SR"",
            ""RS"",
            ""TON"",
            ""TOF"",
            ""TP"",
            ""CTU"",
            ""CTD"",
            ""CTUD"",
            ""Move"",
            ""Eq"",
            ""Ne"",
            ""Gt"",
            ""Ge"",
            ""Lt"",
            ""Le"",
            ""InRange"",
            ""OutRange"",
            ""Add"",
            ""Sub"",
            ""Mul"",
            ""Div"",
            ""NormX"",
            ""ScaleX"",
            ""Call"",
            ""Max"",
            ""Min"",
            ""Limit""
          ]
        },
        ""operand"": {
          ""type"": ""string""
        },
        ""instance"": {
          ""type"": ""string""
        },
        ""dataType"": {
          ""type"": ""string""
        },
        ""in"": {
          ""type"": ""string""
        },
        ""in1"": {
          ""type"": ""string""
        },
        ""in2"": {
          ""type"": ""string""
        },
        ""out"": {
          ""type"": ""string""
        },
        ""pt"": {
          ""type"": ""string""
        },
        ""et"": {
          ""type"": ""string""
        },
        ""pv"": {
          ""type"": ""string""
        },
        ""cv"": {
          ""type"": ""string""
        },
        ""min"": {
          ""type"": ""string""
        },
        ""max"": {
          ""type"": ""string""
        },
        ""val"": {
          ""type"": ""string""
        },
        ""branches"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""array"",
            ""items"": {
              ""$ref"": ""#/definitions/ladElement""
            }
          }
        },
        ""blockName"": {
          ""type"": ""string""
        },
        ""callKind"": {
          ""type"": ""string"",
          ""enum"": [
            ""FC"",
            ""FB"",
            ""SystemFB""
          ]
        },
        ""parameters"": {
          ""type"": ""object"",
          ""additionalProperties"": {
            ""type"": ""string""
          }
        }
      }
    }
  }
}
";

        public static readonly string ApplyPatchSchemaJson = @"{
  ""$schema"": ""http://json-schema.org/draft-07/schema#"",
  ""$id"": ""https://github.com/PROCHOTKILLER/Siemens-tiagen/schemas/apply-patch.schema.json"",
  ""title"": ""TiaGen Incremental Apply Patch Document (v1.0)"",
  ""type"": ""object"",
  ""properties"": {
    ""$schema"": {
      ""type"": ""string""
    },
    ""schemaVersion"": {
      ""type"": ""string"",
      ""default"": ""1.0""
    },
    ""targetDevice"": {
      ""type"": ""string"",
      ""description"": ""Target PLC or HMI device name (auto-detected when a single PLC exists).""
    },
    ""plc"": {
      ""type"": ""object"",
      ""properties"": {
        ""cleanupExternalSources"": {
          ""type"": ""boolean"",
          ""default"": true
        },
        ""tagTables"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""sources"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""instanceDbs"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""technologyObjects"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object"",
            ""required"": [
              ""name""
            ],
            ""properties"": {
              ""name"": {
                ""type"": ""string""
              },
              ""type"": {
                ""type"": ""string""
              },
              ""version"": {
                ""type"": ""string""
              },
              ""ifExists"": {
                ""type"": ""string"",
                ""enum"": [
                  ""Replace"",
                  ""Skip"",
                  ""Fail"",
                  ""Update""
                ],
                ""default"": ""Replace""
              },
              ""parameters"": {
                ""type"": ""object""
              }
            }
          }
        },
        ""startValueOverrides"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object"",
            ""required"": [
              ""dbName"",
              ""memberPath"",
              ""value""
            ],
            ""properties"": {
              ""dbName"": {
                ""type"": ""string""
              },
              ""memberPath"": {
                ""type"": ""string""
              },
              ""value"": {}
            }
          }
        },
        ""deleteBlocks"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""string""
          }
        }
      }
    },
    ""hmi"": {
      ""type"": ""object"",
      ""properties"": {
        ""targetDevice"": {
          ""type"": ""string""
        },
        ""xmlImports"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""connections"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""tagTables"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""textLists"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        },
        ""screens"": {
          ""type"": ""array"",
          ""items"": {
            ""type"": ""object""
          }
        }
      }
    }
  }
}
";
    }
}
