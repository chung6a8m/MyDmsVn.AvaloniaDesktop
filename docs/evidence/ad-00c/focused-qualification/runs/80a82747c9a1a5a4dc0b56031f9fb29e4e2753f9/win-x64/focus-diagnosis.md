# Keyboard input and scroll focus

| Headless comparison | Parent | Candidate |
| --- | --- | --- |
| Source | `5b905e4daebc1ae231f248bc8d0dc921ca16b199` | `80a82747c9a1a5a4dc0b56031f9fb29e4e2753f9` |
| Same focused test class | 22 executed, 13 passed, 9 failed | 22 executed, 22 passed |
| Two-row immediate-character control, separate run | 1 executed, 1 passed | 1 executed, 1 passed |

All four runs had zero runner errors, skips and not-run cases. The Windows 11 x64 host used SDK 10.0.404, .NET 10.0.15, xUnit 3.2.2 and the pinned Avalonia headless platform with Skia. Each runtime came from a separate archive of the indicated Git source and used the same test-source bytes. The XML package records commands, binary and test-source hashes, expected parent failures and selected output. The appendix patch adds an immediate typing assertion to the existing two-row control for this comparison. The 22-case class is part of the candidate. [Focused comparison](focus-comparison.zip).

## Parent reproduction and cause

In both cultures, the warmed Virtualized Price TextBox prepared while detached. Its text was empty during preparation. The default grid focus attempt therefore occurred before attachment. When it attached, the original Price value was present with selection 0..0. The DataGrid still owned focus when the input event arrived, so the character missed the editor. Toggling Gift was unnecessary to reproduce the failure. The corresponding Nested editor prepared attached and selected the existing decimal. The first-use Virtualized Price control accepted a digit at the end of its initial `0`. The two-row reverse path also accepted that digit. The instrumented parent trace records preparation, attachment and routed-input target separately from the uninterrupted proof run.

Pressing the vertical thumb moved focus from the TextBox to the DataGrid before scrolling and collapsed selection 1..3 to 1..1. In the 500-row fixture the first displayed slot moved from 0 to 208. Virtualized detached its editor, whereas Nested kept it attached but hid it. On return the same editor reappeared but focus remained on the grid. The next digit left `-23` unchanged. Vertical-only and combined thumb gestures reproduced the issue in both modes. The combined case changed one axis at a time and checked the held axis. With a body wheel, forced focus loss during row recycling can leave focus empty. In Nested the existing LostFocus handler can release the hidden edit transaction. Horizontal-only wheel and thumb remained working controls.

## Candidate and ownership

Keyboard Tab navigation completes the target layout while the DataGrid owns focus. If the freshly entered cached numeric editor still lacks focus, navigation focuses it and selects its text. Immediate `7` replaces `1,25` or `1.25` in both modes, with selection collapsed at caret 1, on the same line. The Gift value changes on commit, and the committed Price remains 1.25 with one commit. The cold Price control retains its prior insertion behavior.

The view records the current selection before a vertical wheel or vertical thumb transfers focus. It only parks focus on the grid after a wheel actually hides or detaches the editor and the window has no focused control. It suppresses the hidden editor's automatic end only during this owned scroll. On return to the same window/row, if the grid still owns focus, it restores the same TextBox and its selection. User focus transfers, window deactivation and view/editor disconnect revoke this temporary ownership. The proof sends the return gesture and next digit consecutively and inspects state afterwards. Selection 1..3 of `-23` becomes `-7`, caret 2. The original line still has committed quantity 1, zero commits and its own Gift. Separate tests activate the actual lookup, change documents, activate another window, or close the document while away and verify typing in the new owner.

A development candidate unconditionally yielded focus at the start of a vertical wheel. A clamped wheel followed by a small visible-row wheel caused two focus losses and cleared simulated preedit `đ` in both modes. The final candidate preserved preedit through that sequence with zero focus losses. Synthetic preedit here does not establish active native composition. Selection continuity in this run uses the same TextBox, including detach/reattach. Editor replacement across a document/window recreation has separate caret/draft semantics.

The archive SHA-256 is `500d5262f8851f3c2c238d2bc4bfa2df6cb807b2d713cf30248bc761fd259d66`. Sanitized XML retains the case results while omitting host, account and absolute scratch paths. The manifest includes hashes of the original local XML. The independent archive builds have their own DLL identities. Native self-contained launch and input receipts carry their own package and loaded DLL hashes.
