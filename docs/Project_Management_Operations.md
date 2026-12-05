
# Manage Factory projects in Dagu

Open [the local Dagu dashboard](http://127.0.0.1:18791/dags) and sign in. The Factory adds four native workflows.

| Workflow | Use |
|---|---|
| **create-project** | Create a GitHub repository and initialize a new checkout with a single README commit. The default visibility is private. Leaving the repository blank uses your authenticated personal GitHub account and the project ID. |
| **register-project** | Choose **local** to register an existing checkout or **import** to clone a GitHub repository into a new directory. The target branch defaults to the current GitHub default branch. |
| **configure-project** | Update the selected project's supported settings for future goals. Review the changed field names and the full before-and-after configurations. |
| **list-projects** | Open the **registered-projects.json** artifact to find repositories, checkout paths, target branches, configured checks, tool availability and warnings. |

## Preview and approve

Choose **Start** and fill in the native form. Choose a technology profile and a unique project ID such as my-project-v1. Start the ID with a lowercase letter and use up to 40 lowercase letters, digits, or dashes. Enter the human-readable title in Display name. Creation and import require an unused checkout destination under an existing parent directory. A local checkout must already have a matching GitHub `origin` and target branch. Existing working files and uncommitted edits are preserved.

Open **Artifacts → project-preview.md**. Review the GitHub account, repository, visibility, local and staging paths, target branch, validation and tool warnings. In **Actions → approve_change**, choose **approve** or **cancel**, enter a review note, and select **Complete task**. Approval is tied to the saved preview and Dagu run. Creation, cloning, and registry changes begin after approval.

The **project-result.json** artifact records the resulting project settings. Reopen the **Start** dialog in **goal-intake** to see the new project. The Factory rewrites the generated selector definition and Dagu 2.27.0 reads the updated file while running. Already running and approved goals retain their saved settings.

For example, enter `android-puzzle` and select **godot-android** to create a private Android puzzle project. Its initial checkout contains a README. The Godot and .NET gates become applicable when the corresponding root-level scaffold files appear. Select **Godot**, **Mobile**, and **Context7** when the Cline configuration supports them.

## Technology and advanced settings

The version-controlled profiles cover Python, C# / .NET, Godot .NET / Android, Node.js / TypeScript, Angular, React, and Custom. Each profile supplies tool requirements, resource classes, coding standards, documentation conventions, MCP recommendations, validation and packaging conventions. An absent scaffold records a skipped gate. Once the relevant marker exists, the gate must pass. The result lists skipped gates explicitly.

The forms accept comma- or newline-separated documentation paths and resource classes. Coding standards use one entry per line. Blank fields use the profile defaults during registration and keep existing values when configuring. Use `-` to clear a list. A memory floor of `0` disables the optional threshold. Select a trusted preset for Custom validation. Model and arbitrary shell commands stay outside these forms. Check required MCP servers in your Cline configuration, since Dagu can record the requirements but cannot verify another application's MCP connections.

Node profiles expect a root `package.json`, a committed npm lockfile, and non-interactive build and test scripts. The .NET and Godot profiles expect their scaffold at the repository root. Python enables pytest when `pytest.ini` or `conftest.py` is present at the root. Tool checks use the Factory host's PATH and report missing executables before approval.

## Recover an interrupted operation

Retry the failed **apply** step on the same Dagu run. The Factory verifies the original approval and reconciles the saved GitHub repository identity and staging checkout. An ambiguous repository creation is retried against the same owner/name. A repository is only adopted if it matches the saved creation intent, visibility and run marker.

If a GitHub name, branch, or local directory conflicts with the preview, inspect the saved artifacts before retrying. An incomplete clone or altered staging checkout may require moving it aside yourself after inspection. The Factory leaves existing directories and repositories in place. If the registration was saved but the selector update failed, retrying the same approved step refreshes the selectors.

## Browser acceptance checks

1. On an isolated or disposable test setup, open **create-project → Start**, enter an unused project ID, choose **godot-android**, and submit the form.
2. Verify that the preview shows the expected GitHub and checkout paths and that no repository is created before approval.
3. Review and approve the preview in Dagu. After **apply** succeeds, inspect **project-result.json** and open the **goal-intake** form again. The new project should appear without restarting Dagu.
4. Register another disposable repository through **register-project → Start → import**. Use **list-projects** to inspect both registrations.
5. In **configure-project**, change the display name, compare the current and proposed values, approve, and verify that an existing goal still uses its original configuration.
6. Attempt a duplicate ID and a path with a traversal segment. Dagu should report actionable Factory errors.

Run `scripts/Test-ProjectManagement.ps1` after building the Release CLI to exercise these same Dagu actions against an isolated authenticated Dagu server and bare Git remotes. The test injects a lost create response, retries the same approved step, and verifies that the original remote is reused. The test fixture makes no live GitHub writes.

These workflows cover project setup and configuration. Use **goal-intake** and the existing supervised implementation workflow for development. Technology profiles record packaging conventions for a future release workflow.
