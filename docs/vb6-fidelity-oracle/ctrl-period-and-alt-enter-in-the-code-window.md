## Ctrl+. and Alt+Enter in the code window (2026-12-25, VB6's IDE 6.00.9782)

**The probe.** VB6's own IDE on the Win10 guest on 2026-12-25 (hexide-vb6), for #8899. Each case in a VB6 of its own: put the caret somewhere, press the key, list the open windows, type a `Q` where the caret is, and copy the whole text. The same without the key is the control.

**Neither key does anything.** The text, the caret and the selection stay as they are, and no window or menu opens.

| Caret | Ctrl+. | Alt+Enter |
|---|---|---|
| inside a word | nothing | nothing |
| after an object and its dot | nothing | nothing |
| a dot just typed, the member list open | nothing: the list stays open | not tried |
| a whole line selected | nothing: it stays selected | nothing: it stays selected |
| on a new blank line | not tried | nothing: no new line |

**The keys do arrive:** Ctrl+J, sent the same way, opened the member list at the first two places.
