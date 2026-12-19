# Scene Health Inspector

Scene Health Inspector (SHI) is a Unity Editor extension designed to help developers identify potential issues within their scenes before they become problems during gameplay.
The tool provides configurable validation checks, organized results, and the ability to ignore individual findings that developers have intentionally left unchanged.
The intent is not to replace Unity validation but to offer a simple checklist prior to gameplay with easy location finding.

## Features
- **Missing Script Detection:** Identifies GameObjects containing missing script components.
- **Reference Validation:** Detects missing and unassigned serialized object references.
- **Configurable Scanning:** Allows developers to enable or disable checks for missing scripts, project script references, and built-in/package component references.
- **Organized Findings:** Groups results by GameObject, component, and field.
- **Active and Ignored Findings:** Separates active issues from ignored findings to keep the results organized.
- **Persistent Ignore Settings:** Remembers ignored findings across scans and Unity Editor sessions.
- **Automatic Ignore Cleanup:** Removes ignored status when a scan confirms that an issue has been resolved.
- **Object Location:** Selects and highlights the GameObject associated with a finding.
- **Copy Results:** Copies the inspection report to the clipboard.

## How to Use
1. Open a scene in Unity.
2. Locate the Scene Health Inspector eye icon in the Scene view toolbar.
3. Click the icon to open the inspection window.
4. Expand **Validation Options** and select the checks you want to perform.
5. Click **Scan Scene** to inspect the active scene.
6. Expand the results to review the identified issues.
7. Use **Locate Object** to find an affected GameObject.
8. Check **Ignore this finding** to move an issue into the Ignored Findings section.
9. Click **Copy Results** to copy the inspection report or **Clear Results** to clear the displayed findings.
**Note:** Changing validation options does not automatically rescan the scene. Click **Scan Scene** again to update the results.

## Testing
The included `SampleScene` contains intentionally configured test objects:
- `TestMissingScript` demonstrates missing-script detection.
- `ReferenceTestObject` demonstrates serialized reference validation.
These objects are intentionally included to demonstrate the tool's functionality.

## Technical Implementation
Scene Health Inspector uses Unity's Editor scripting APIs, including `EditorWindow`, `ToolbarOverlay`, `SerializedObject`, and `SerializedProperty`.
The inspector examines the active scene and its child GameObjects, including inactive objects. It performs only the validation checks enabled by the developer.
Validation preferences and ignored-finding identifiers are stored locally using `EditorPrefs`. Persistent ignored findings use Unity's `GlobalObjectId` to identify saved scene objects across Editor sessions.
The tool does not modify scene objects or automatically repair detected issues.

## Development Environment
- **Engine:** Unity 6.6
- **Language:** C#
- **Purpose:** GDT-110 Game Engine Architecture project

## Current Limitations and Future Improvements
Scene Health Inspector is a functional prototype with additional validation capabilities planned.
Future improvements may include:
- Physics and collider configuration checks.
- UI event and scene configuration validation.
- More advanced detection of references initialized through code.
- Detailed explanations and suggested fixes for findings.
- Additional customizable validation rules.

An unassigned reference is reported as a warning because it may be intentionally empty or assigned during runtime. The current implementation does not determine whether every unassigned reference represents a gameplay problem.

## Project Status

**Functional prototype.** Continued development is planned.
