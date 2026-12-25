# Code map

One line for each source file, made by `tools/code_map.py` from the files' own descriptions. Search here before the source.

| Page | Folder | Files |
|---|---|---|
| [The game's PC and phone layer](platform.md) | `Assets/Scripts/_Ours/PcPlatform` | 121 |
| [The player around the game: first start, data files, settings](player.md) | `Assets/Scripts/_Ours/Player/PcPlatform` | 104 |
| [Joining our code to the game's generated code](graft.md) | `Assets/Scripts/_Ours/Player/Graft` | 16 |
| [The converter that reads the user's own game files](converter.md) | `Assets/Scripts/_Ours/Player/Converter` | 129 |
| [Game features](features.md) | `Assets/Scripts/_Ours` | 108 |
| [Unity Editor tools and builders](editor.md) | `Assets/Editor` | 20 |
| [The setup and the release](setup.md) | `setup` | 101 |
| [Tools and their tests](tools.md) | `tools` | 42 |

Not in the map: the tests (`setup/tests`, `tools/tests`: named after what they check), the changes to the game's code
(`tools/editlayer`: one file for each method or type, named after it) and other people's code (`Packages`, `vendor` folders).
