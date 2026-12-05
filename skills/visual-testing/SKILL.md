---
name: visual-testing
description: Verify web, desktop, mobile, and game interfaces while minimizing screenshot uploads. Use for layout and rendering checks, emulator or device testing with Mobile MCP, visual regressions, and tasks that read or capture multiple screenshots.
---

# Visual testing

## Choose the evidence

1. Identify the behavior or visual detail the check must verify. Use test results, logs, or the UI hierarchy when they can establish the result.
2. Use a screenshot for checks that require pixels, such as clipping, overlaps, visual alignment, or rendering. Capture or open one image for the relevant state. Use an existing screenshot if it still shows that state.
3. Keep the rest of a screenshot set as local artifacts and report their paths. Open another image when it shows a distinct state needed for the check, such as a different layout, an animation frame requested by the user, or the result of a fix. Use the existing image when discussing the same state again.

## Handle an upload limit

If ChatGPT or the Gateway reports an upload quota, stop sending attachments until the displayed retry time or until uploads are available again. Continue with tests, logs, and the UI hierarchy where they are sufficient. Report which visual checks still need evidence. Use the saved local screenshot when resuming the visual check.

## Examples

- To confirm that a tap selected a unit, check the selection state or logs. To check whether the selection outline overlaps the minimap, inspect one screenshot of that state.
- For a layout regression at two aspect ratios, inspect one image for each ratio that needs visual verification. Keep additional captures local unless they show a difference that matters to the result.
