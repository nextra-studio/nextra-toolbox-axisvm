# Assistant link

![Assistant link toolbar icon](../images/Assistant-icon.png) Lets Claude, ChatGPT (Codex) and other assistants use the toolbox on the model that is open in AxisVM. You ask in your own words; the assistant picks the tool, tells you what it will change, and reads the results.

![Assistant link window](../images/Assistant.png)

## Set up

1. Install the toolbox with `Install-Addons.bat`. It also puts the server program in `%LOCALAPPDATA%\NextraToolbox\assistant`.
2. In AxisVM open **N. Assistant link (WIP)** and copy the line for your assistant:

| Assistant | What to do |
|---|---|
| Claude Code | Paste the copied line in a terminal. |
| Claude Desktop | Open `nextra-axisvm-toolbox.mcpb` from the `Assistant` folder of the download, or paste the copied text in its configuration file. |
| Codex | Paste the copied text in `config.toml`. |
| [nextra.axisvm](https://nextra.studio) and nextra.rhinogh | Nothing to copy: the installer gives them the toolbox. If you install one of them later, press **Add the toolbox to them**. |

3. Start the assistant again.

The newest nextra.axisvm and nextra.rhinogh also have a switch: **Settings > Skills > Nextra Toolbox for AxisVM**. You can use it as soon as the toolbox is installed. Switched on, the assistant gets the skill and the tools of the toolbox, and after an update of the toolbox it gets the new ones by itself. The programs stay separate: each has its own installer and its own updates.

The skill (`nextra-axisvm-toolbox-skill.zip`) teaches the assistant how to work with AxisVM, Rhino and Grasshopper together. In Claude, add it under Settings, Capabilities, Skills.

## What you can ask

- "Load Hall.axlink.json into AxisVM, but tell me first what will change."
- "Give me the governing loads for the connection of the lines I selected."
- "Check the deflection of these timber beams. It is an office floor."
- "Put the reactions of this model as loads on Foundation.axs."
- "Hinge both ends of all beams at level 3.6."
- "Bring the results back to Rhino."

It has the functions of the other tools in this guide, and can also list parts of the model, read every result, and undo. Drawing, meshing and running the analysis are not part of it: do that in AxisVM, or use nextra.axisvm.

## Good to know

- It works only on an AxisVM that is open on this computer. With more than one open, the assistant asks which one.
- A change is one step: **Ctrl+Z** in AxisVM takes it back.
- **Read only:** start the server with the environment variable `NEXTRA_MODE=ask`. It then reads and explains, and changes nothing.
- An assistant can make mistakes. Check the numbers that matter in AxisVM; every tool names the load case, the place and the unit.
- After an update of the toolbox, start AxisVM and the assistant again.

[All tools](README.md) | [Installation](../INSTALLATION.md)
