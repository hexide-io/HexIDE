# localization Specification

## Purpose
Define how the IDE's own text is translated: where strings come from, how a language is chosen and applied,
and the guarantees that keep a translated IDE usable even when a translation is incomplete.

VB6 solved this by shipping a different build per language, which was a distribution constraint of its era
rather than a design. One build carrying the in-box languages is the modern answer, and it is worth doing properly
here for a reason specific to this project: the people most likely to still be maintaining VB6 code are
distributed across a lot of countries, and an English-only IDE excludes them for no good reason.

Which languages ship, and how a pack is produced, are a separate capability (`language-packs`). This one is
the mechanism.

## Requirements

### Requirement: Templated Options choices SHALL expose the text they show
The Language, Region and Theme combo box item containers in Options SHALL expose an automation name
equal to the text the item shows, without changing the item's string representation. Where the shown text is
translated, such as "System default" and the high-contrast themes, the automation name SHALL be the
translated text.

#### Scenario: A screen reader opens a language, region or theme list
- **WHEN** a Language, Region or Theme dropdown opens in Options
- **THEN** each item automation peer reports the text the item shows, rather than record details or a
  theme pack's id

### Requirement: The Language list SHALL name each language in itself
Each shipped language in the Language list SHALL show its own name and then its English name, whatever language the IDE is in,
or the name once where both are the same (#8544). The list SHALL be sorted by the text it shows, in an order that doesn't depend
on the machine's culture, with "System default" first. Typing letters while the list has the focus SHALL go to the first language whose own name begins with
them, or else whose English name does, accents aside, and SHALL NOT pick it: picking a language switches to it at once.

#### Scenario: Finding one's own language in an IDE one can't read
- **GIVEN** the IDE is in Japanese
- **WHEN** a German speaker opens the Language list
- **THEN** a row reads "Deutsch – German", under D

#### Scenario: Typing a language's name
- **GIVEN** the Language list has the focus
- **WHEN** the user types "de"
- **THEN** the list is open at "Deutsch – German", and the language hasn't changed
- **WHEN** the user presses Enter
- **THEN** the IDE is in German, with the question whether to keep it

### Requirement: Program results about IDE-owned text SHALL be English
Refusals of edits to text only the IDE changes, and a save's notes about text it rewrote, SHALL be
English when returned to a program, including automation replies and add-in results. Where they name a
format's regions they SHALL use the format's English phrase, or "read-only text" when none is supplied.

#### Scenario: An add-in's range edit is refused in a non-English IDE
- **GIVEN** the IDE uses a non-English language
- **WHEN** an add-in's range edit is refused because it would change read-only text
- **THEN** the entire result is English, including the sentence around the format's findings

#### Scenario: A program replaces a file held read-only in a German IDE
- **GIVEN** the IDE uses German and holds the entire file read-only
- **WHEN** a program attempts to replace its content
- **THEN** the refusal is entirely English and the buffer is unchanged

#### Scenario: An add-in inserts a line break before read-only text in a German IDE
- **GIVEN** the IDE uses German
- **WHEN** an add-in inserts a line break that would separate a line from its hanging read-only text
- **THEN** the refusal and its advice are entirely English and the buffer is unchanged

### Requirement: People SHALL see the IDE's own words for IDE-owned text
A message a person sees about text only the IDE changes SHALL use a localization key in the active
language, in the IDE's own words, naming no format's parts. This includes a refused rename, a refused
breakpoint or bookmark, Find skipping matches, and Replace All reporting skipped matches.

#### Scenario: Find skips read-only matches in a non-English IDE
- **GIVEN** the IDE uses a non-English language
- **WHEN** Find finds matches only in read-only text
- **THEN** its message uses the active language and explains that only the IDE changes that text
- **AND** it names no format's parts

### Requirement: Every user-facing string SHALL be addressed by a key
Text shown to the user SHALL be referenced by a stable key resolved at display time, and SHALL NOT be
written as a literal at the point of use.

A literal is invisible to translation: nothing lists it, nothing reports it missing, and it surfaces as a
stray English word in an otherwise translated dialog. Making the key the only way to obtain text means the
set of translatable strings is enumerable, which is what every other guarantee here depends on.

#### Scenario: Adding a new piece of interface text
- **WHEN** interface text is added
- **THEN** it is added as a key with a canonical English value, not as a literal

#### Scenario: Empty document area
- **WHEN** no document is open
- **THEN** the document dock resolves `Str.Dock.NoDocumentsOpen` in the active language
- **AND** changing language updates the empty text, including in split document docks

#### Scenario: Renaming a symbol in the code window
- **WHEN** the code window opens the Rename input dialog
- **THEN** its prompt and title resolve `Str.CodeEditor.Dialog.RenamePrompt` and `Str.CodeEditor.Dialog.RenameTitle` through the active localization service

#### Scenario: Refusing an empty or duplicate component name
- **WHEN** a control or form rename is refused because the name is empty or already used in the form
- **THEN** the Properties window and `set_control_property` use the active language's naming refusal key

#### Scenario: Project-load diagnostics cross the runtime boundary
- **WHEN** the runtime deserializer or project loader reports a form- or module-load warning to the IDE
- **THEN** it supplies a localization key and separate arguments, and the IDE resolves them in its current language
- **AND** the project-load heading, remaining-warning count and skipped ActiveX Document notice use localization keys
- **AND** a runtime host without localization retains an English diagnostic
- **AND** warnings describe the affected content rather than internal development phases

#### Scenario: Call Stack row automation names
- **WHEN** Call Stack rows are rebuilt at a stop in either debugger
- **THEN** their automation names use the active language's row-name format with the frame name and line
- **AND** the row's string representation uses the same text for selection summaries without a container
- **AND** a language change while stopped is reflected when the rows are next rebuilt

### Requirement: Language-server configuration problems SHALL use the active IDE language
The LSP configuration loader and its readers SHALL return a message code and separate arguments for each
problem. The Language Servers view SHALL resolve the code through the active language pack, including
when the language changes while the view is open. Logged messages SHALL remain English.

#### Scenario: A disabled server in Bulgarian
- **WHEN** the Language Servers view changes from English to Bulgarian
- **THEN** its disabled-server problem uses Bulgarian prose and preserves the server id and `"enabled": false`
- **AND** the loader's original English message remains available for logging

### Requirement: Arguments and quotation marks in language-server configuration problems
JSON field names, values, server identifiers, paths, pointers and diagnostic locations SHALL remain
verbatim arguments. Exception details SHALL remain verbatim after a localized explanation of the failed
operation. Quotation marks around option values SHALL come from the pack template and match the other
quoted values in that message.

#### Scenario: Quoted option values
- **WHEN** a language-server configuration problem quotes an option value
- **THEN** the quotation marks come from the pack template and match the other quoted values in that message

### Requirement: Field-list headings in language-server configuration problems
Field-list headings SHALL be complete localized strings, without English singular, plural or verb
fragments assembled by the loader. A single unknown field SHALL select a complete singular heading
where the language distinguishes it.

#### Scenario: Multiple unknown fields in Japanese
- **WHEN** an entry contains multiple unknown JSON fields and the active language is Japanese
- **THEN** a Japanese field-list heading precedes the original field names, without English plural fragments

### Requirement: Wrapping language-server configuration problems
Problem lines SHALL wrap within the tab while remaining selectable, including the final diagnostic location.

#### Scenario: Selecting a wrapped problem line
- **WHEN** a problem line wraps within the tab
- **THEN** it remains selectable, including the final diagnostic location

### Requirement: Program dialog captions SHALL be independent of the IDE language
Program MsgBox and InputBox controls SHALL use Windows' button captions on Windows, through
`MB_GetString` with command ID minus one, and English captions elsewhere (#4250). A null native string
SHALL fall back to English for that button. Native `&` mnemonics SHALL become Avalonia `_` access keys,
and `&&` SHALL become a literal ampersand.

#### Scenario: A program asks a question in a French IDE
- **WHEN** a program opens a Yes/No message box in an IDE using French
- **THEN** its buttons use Windows' captions on Windows and English Yes and No elsewhere, independently of the IDE pack
- **AND** the buttons return the same results as before

### Requirement: Language of IDE prompts
IDE prompts SHALL continue to use the active language pack.

#### Scenario: Make Project cannot make a program
- **WHEN** Make Project finds no startup project, runs in a browser or on an unsupported system, lacks the standalone runtime, or encounters an unexpected error
- **THEN** the message is resolved through the active language pack
- **AND** the unsupported-system message names supported operating systems rather than asking for a source-code search
- **AND** an unexpected error uses the Error icon and says the program was not made, followed by the exception detail

### Requirement: Program dialog prompts and titles
The program's prompt and explicit title SHALL remain its own text; an omitted title SHALL use App.Title,
with a host-supplied distribution name when there is no project.

#### Scenario: An omitted title without a project
- **WHEN** the program omits the title and there is no project
- **THEN** the title uses App.Title with a host-supplied distribution name

### Requirement: English SHALL be canonical and SHALL be the fallback for every key
The English pack SHALL define every key, other packs SHALL only override keys they translate, and any key a
pack does not carry SHALL resolve to its English value.

#### Scenario: A pack missing a key
- **WHEN** the active language does not define a key
- **THEN** the English value is shown

#### Scenario: A partially translated language
- **WHEN** a pack translates only some keys
- **THEN** the IDE is fully usable, showing translations where they exist and English elsewhere

This is what makes an incomplete translation safe. A pack that had to be complete before it could ship would
mean no pack ships until it is finished; merging over English means a half-translated language is usable
immediately and improves incrementally. The failure mode it removes is the important one — a missing key
renders as English rather than as a blank control, and a blank control is indistinguishable from a broken
IDE.

### Requirement: Language selection SHALL NOT change the process culture
Choosing a language SHALL select a set of strings and nothing more, and SHALL NOT alter the culture used for
parsing or formatting numbers, dates or currency.

#### Scenario: Running a program with a non-English IDE language
- **WHEN** the IDE language is changed and a VB6 program is run
- **THEN** the program's numeric parsing and formatting are unchanged

The interpreter's correctness depends on it. A VB6 program's source literals are read by a fixed rule, always
with a point, and the IDE pins its threads to an invariant culture so that this holds; a localization
mechanism that changed the thread's culture would alter how a running VB6 program interprets its own numeric
literals as a side effect of the IDE's menu language. What a program writes and reads at run time (`CStr`,
`Format`, `CDate`, a String stored into a number) follows the user's regional settings instead, as VB6's does.
The interpreter takes those as its own locale at startup, before the pin, rather than from the thread
(`VbLocale`, #777). So the IDE's language, the user's regional locale and the culture of the IDE's threads are
three separate things, and translating the IDE cannot change what a program computes.

### Requirement: Spaces in the program locale
The program locale SHALL replace U+202F and U+00A0 in date/time patterns and AM/PM designators
with ordinary U+0020 spaces (#2102).

#### Scenario: ICU supplies a nonbreaking space before AM or PM
- **WHEN** the program locale's long-time pattern contains U+202F before its AM/PM token
- **THEN** converting a Date to text uses an ordinary space there
- **AND** the original host culture is unchanged

### Requirement: System default SHALL follow the OS UI language
The `system` language selection SHALL resolve from the OS UI culture captured before the invariant thread
culture pin at startup ([#799](https://github.com/hexide-io/HexIDE/issues/799)). Resolution SHALL try an exact neutral-language match, an exact shipped
region match, a neutral-language match on the two-letter code, then canonical `en`. The invariant pin
SHALL remain in place, and the persisted selection SHALL remain `system`.

#### Scenario: British English system language
- **WHEN** the startup UI culture is `en-GB` and System default is selected
- **THEN** the IDE uses the British English overrides, including Colour Palette and Centre in Form

#### Scenario: A region without a shipped regional entry
- **WHEN** the startup UI culture is `fr-CD` and System default is selected
- **THEN** the IDE uses the neutral French pack

### Requirement: A removed saved language SHALL fall back safely
A saved language whose pack and neutral pack are no longer shipped, and which has no user translation
overrides, SHALL resolve to canonical English without an error, using the existing unknown-language fallback.

#### Scenario: Starting with a removed language
- **WHEN** the saved language is Hindi, Persian, Urdu, Latin or Esperanto, or one of their former regions
- **AND** no user translation overrides supply that language
- **THEN** startup applies English with left-to-right chrome

### Requirement: Changing language SHALL take effect immediately
Selecting a language SHALL update the interface without restarting the IDE, including windows already open.

A restart to see a language is a restart to *evaluate* a language, which is enough friction that people stop
trying. It also makes the safety requirement below possible: a change that only took effect on restart could
not be reverted before the user was already looking at it.

#### Scenario: Switching language
- **WHEN** the user selects a different language
- **THEN** the interface changes immediately, including windows already open

#### Scenario: Applying a language to the application resources
- **WHEN** the IDE applies a language
- **THEN** only keys starting with `Str.` in an ordinal comparison are copied from its string map into the application's resources

#### Scenario: Tool labels and debugger placeholders follow a live switch
- **WHEN** the language changes with Object Browser, Locals or Watches already open
- **THEN** the all-libraries entry and members header use the new language, preserving the selected class
- **AND** the Locals ready header and out-of-context watch values update immediately
- **AND** displayed frame names, evaluated values and debugger errors remain intact

#### Scenario: Properties window stays open during a language change
- **WHEN** the IDE language changes while a property is selected
- **THEN** existing property descriptions and category headers update to the active language
- **AND** the selected property, its value and category expansion state are preserved

### Requirement: A language change SHALL be revertible without reading the new language
After a language change the IDE SHALL offer to keep or undo it in a way that does not require reading the
new language, and SHALL undo it automatically if not confirmed within a short period.

#### Scenario: Selecting a language the user cannot read
- **WHEN** the user changes to a language and does not confirm
- **THEN** the IDE reverts to the previous language on its own

#### Scenario: Confirming the change
- **WHEN** the user confirms the new language
- **THEN** it is kept and persists across restarts

#### Scenario: Confirming a change an automation client asked for
- **WHEN** `set_ide_language` opens the confirmation and Keep is pressed, with no Options dialog behind it
- **THEN** the language persists across restarts, as it does when confirmed in Options and closed with OK
- **AND** Revert, or the confirmation timing out, saves nothing

This is the one setting that can lock the user out of the control that undoes it. Someone who selects a
language they cannot read — by accident, or to see what it looks like — must not have to navigate an
unreadable menu to get back. Presenting the choice in both languages and reverting on inaction makes the
mistake self-correcting.

### Requirement: Text direction SHALL follow the pack, but the design surface SHALL NOT mirror
A pack SHALL be able to declare a right-to-left direction, which SHALL apply to the IDE's own chrome
including dialogs. The form design surface SHALL remain left-to-right regardless of the interface language.

#### Scenario: A right-to-left interface language
- **WHEN** a right-to-left language is active
- **THEN** the IDE's panels, menus and dialogs mirror

#### Scenario: Opening a shared desktop dialog under a right-to-left interface
- **WHEN** Arabic or Hebrew is active and the IDE opens About, InputBox, MessageBox, Font, Color or Print
- **THEN** the shared dialog window SHALL take the active language pack's flow direction
- **AND** its content SHALL inherit that right-to-left direction (#2874)
- **AND** program MessageBox and InputBox windows and their content SHALL remain left-to-right by default, independently of the IDE language. A program MessageBox SHALL honour `vbMsgBoxRight` by right-aligning the prompt and `vbMsgBoxRtlReading` by mirroring the icon and button order; both together place the prompt beside the icon on the right (#3014, measured in #3958). On Windows, program MessageBox windows with `vbMsgBoxRtlReading` SHALL request `WS_EX_LAYOUTRTL` (0x00400000) through the window styles callback (#3973, measured in #3958). For those Windows windows, client-coordinate mouse messages SHALL be un-mirrored before Avalonia processes them so the displayed button receives the click; screen-coordinate messages SHALL remain unchanged. Linux and macOS title bars remain window-manager-owned and unchanged.
- **AND** Font, Color and Print SHALL stay mirrored even when opened by a running program’s CommonDialog: they stand in for system dialogs, follow the interface language, and use IDE language-pack text
- **NOTE** this is the chosen scope, not a measurement on Hebrew Windows; neither dialog distinction has been measured there

#### Scenario: Designing a form under a right-to-left interface
- **WHEN** a form is open on the design surface under a right-to-left language
- **THEN** the canvas and the controls on it are not mirrored

#### Scenario: Icon direction under a right-to-left interface
- **WHEN** a right-to-left language is active
- **THEN** drawn command icons and tree chevrons SHALL follow Avalonia's inherited mirroring without an additional flip
- **AND** Object Browser navigation glyphs drawn as text SHALL flip horizontally
- **AND** Start's play icon SHALL retain its left-to-right appearance in menus and toolbars

Scissors, magnifiers and other non-navigation icons retain their existing inherited mirroring; no additional
exceptions are selected here (#40).

Direction is a property of the language being read, and chrome is read. A form being designed is a different
thing: VB6 positions controls at absolute coordinates, and the form has its own right-to-left property that
belongs to the application being built. Mirroring the canvas with the IDE would move the developer's
controls to the other side of a form whose layout they did not change.

### Requirement: IDE prompts own their dialog controls
The IDE SHALL use its own message-box and input-box controls, separate from the running program's
`HexIDE.Runtime.Dialogs` controls (#3513). They SHALL retain their existing language resources, theme
keys, automation names and visible behavior. Only the built-in engine's program-dialog boundary SHALL
name the runtime dialog namespace in IDE product code. Color and Print controls SHALL belong to the IDE.

#### Scenario: An IDE prompt while a program is running
- **WHEN** the IDE asks its own question or requests text
- **THEN** it uses an IDE-owned control and the active interface language and direction
- **AND** the program's MsgBox and InputBox use program-only runtime controls, with Windows button captions on Windows and English elsewhere (#4250)
- **AND** the program's omitted title uses App.Title, with a host-supplied distribution name when there is no project
- **AND** automation recognizes both kinds of box

### Requirement: A pseudo-localized mode SHALL exist to find untranslated text
The IDE SHALL provide a generated pseudo-localized mode covering every canonical key, in both directions,
available to developers and not offered to end users.

#### Scenario: Auditing for untranslated text
- **WHEN** a developer runs the IDE pseudo-localized
- **THEN** any text still appearing in plain English is a string that was not keyed

#### Scenario: The end-user language list
- **WHEN** a user chooses a language
- **THEN** the pseudo-localized modes are not among the options

It is the completeness oracle: with every key visibly transformed, anything still rendering as plain English
is a string somebody wrote as a literal. Generating it from the canonical set rather than maintaining a file
means it can never drift out of date. Keeping it out of the end-user list matters because it is unreadable
by design — offering it as a language would be offering a way to break the IDE.

### Requirement: A regional language SHALL fall back through its neutral language
Where a language is chosen with a region, resolution SHALL try the regional pack, then the neutral language,
then English.

Most regional differences are a handful of words, so requiring a full pack per region would mean either
duplicating a translation many times or offering no regions at all. Falling back through the neutral means a
region can exist to carry only what it actually changes, and can exist with no pack at all where it changes
nothing.

#### Scenario: A region that overrides some words
- **WHEN** a regional language defines only some keys
- **THEN** those keys use the regional value and the rest come from the neutral language

#### Scenario: A region with nothing to override
- **WHEN** a region carries no overrides at all
- **THEN** it is still selectable and resolves entirely through its neutral language

### Requirement: Only one language change SHALL await confirmation at a time
While a language change is awaiting confirmation, another language change SHALL be refused, and nothing SHALL
be applied by the refused change.

#### Scenario: A second change while the first is unconfirmed
- **WHEN** a language change is awaiting confirmation and another change is requested
- **THEN** the second is refused, the first's confirmation is still the only one open, and not confirming it returns the IDE to the language it had before either

A change that is not confirmed reverts to the language active when it was made. A second change made while the
first is unconfirmed would record the first's unconfirmed language as the one to return to, so whichever
resolved last would decide where the IDE ended up. That could leave the IDE in a language nobody kept.

### Requirement: Desktop language confirmation
On desktop, the confirmation SHALL be modal over the topmost visible window in the main window's ownership
chain, regardless of activation, so Options cannot change Language or Region underneath it.

#### Scenario: Automation opens a gate while Options is open
- **WHEN** a language confirmation opens while Options is open, regardless of which window is active
- **THEN** the gate is owned by the topmost visible window in the main window's ownership chain
- **AND** Options cannot accept Language or Region input until the gate closes

### Requirement: Brand text resolves per entry
A brand's tagline and each additional credit SHALL accept a string or a `text`/`translations` object.
About SHALL resolve each through the UI locale, its neutral pack (including Chinese script mappings),
`en`, then required `text`. Translations SHALL use the plain entries' validation limits.
Credits SHALL remain append-only after HexIDE's protected upstream credits.

#### Scenario: A region translates only the tagline
- **WHEN** a brand has a French tagline and credits, a Canadian French tagline, and an untranslated sponsor credit
- **AND** the user opens About in Canadian French
- **THEN** the Canadian tagline, French credits and fallback sponsor text appear
- **AND** HexIDE's own credits remain first

### Requirement: HexIDE's own questions keep its own words
A profile's texts SHALL NOT replace the text of a question that only a person answers, on its buttons, in its title or anywhere in
its window. The same SHALL hold for what HexIDE says when it won't do something, for the settings that allow something, for AI
Chat's text, and for what says that a tool is driving the IDE. A person's own translations, the shipped packs and a product's name
SHALL still apply to them.

#### Scenario: A profile with a text for every key
- **GIVEN** a profile that supplies a text for every key HexIDE has, in the active language
- **WHEN** a question about running a project's code opens
- **THEN** its title, its text and its buttons read as they do without the profile
- **AND** the menus read as the profile says

#### Scenario: A person's own translation of a question
- **GIVEN** that profile, and a translation of the question that the person made in the Translation Editor
- **WHEN** the question opens
- **THEN** it reads as the person translated it

#### Scenario: A question added later
- **WHEN** a question that only a person answers is added, and the tests that read every question's words have no case for it
- **THEN** the build fails

### Requirement: Docking chrome follows the active language
The IDE SHALL localize all 36 user-facing docking menu and drag-preview resource strings
from its language packs, including access keys, at startup and on every language switch.
Developer-only docking debug labels are excluded.

#### Scenario: Switching docking menus to a pseudo language
- **WHEN** the user switches to Pseudo (LTR)
- **THEN** tool-pane, document-tab, pinned-tool and tool-tab menus and drag-preview labels use bracketed pseudo text

#### Scenario: Dragging a document tab with a translated status
- **WHEN** a document tab is dragged in any shipped language
- **THEN** its preview widens beyond the tab's preferred width as needed to fit the title and reserved status allowance
- **AND** Dock, Float and None status labels fit in full alongside the title (#3802)

### Requirement: Owned add-in keys resolve as IDE chrome keys
The IDE SHALL resolve an allowed add-in title key through the same localization service as its own chrome,
including shipped, profile and user text and Pseudo transformation. Registration SHALL verify the key against
the canonical pack and its add-in owner allow-list before display. AI Chat's pane and Tools item SHALL use
translated keys in every shipped neutral pack.

#### Scenario: Language changes with an add-in pane open
- **WHEN** the user switches from English to German with AI Chat registered
- **THEN** its pane and Tools item show `KI-Chat` without reinitializing the add-in

#### Scenario: Pseudo coverage
- **WHEN** Pseudo is active
- **THEN** AI Chat's pane title and Tools label are bracketed like other IDE chrome keys

### Requirement: Startup refusals follow the operating system language before settings load
Before settings can be read, descriptor refusals and invalid command-line flag diagnostics read by a
person SHALL use shipped language-pack keys resolved through `system`. Descriptor exceptions SHALL
retain English `Message` text for programs and logs and carry the localization key and arguments
separately. Field names, paths, product names, flag names, sizes and limits SHALL remain arguments.

#### Scenario: Broken descriptor on a French operating system
- **WHEN** the OS UI language is French and the installation descriptor has an invalid field
- **THEN** startup refuses with a French explanation and caption before opening user state
- **AND** the descriptor path and field name remain unchanged
- **AND** the exception's `Message` remains English

#### Scenario: Invalid startup flag on a French operating system
- **WHEN** the OS UI language is French and a startup flag is refused
- **THEN** the diagnostic is French and retains the flag spelling, product name and supplied invalid value

### Requirement: Language-pack areas join each layer the IDE reads
The IDE SHALL read registered language-pack areas beside its own packs. An area is a folder of `{id}.json` files in
the IDE's pack format. Each area's English SHALL join the canonical fallback. Each area's file for a neutral or a
region SHALL merge into that layer, after the IDE's own pack and before the profile and user tiers.

#### Scenario: A region over its neutral
- **WHEN** an area has a French file and a Canadian French file, and the IDE is in Canadian French
- **THEN** a key in the region's file reads from it, and a key only in the neutral's file reads from that

### Requirement: An area decides neither language nor direction
An area SHALL NOT make an unknown language resolve, and SHALL NOT set the reading direction, which stays the IDE
pack's. Pseudo text and the Translation Editor's "secretly English" rule SHALL treat an area's keys as the IDE's own.

#### Scenario: A file declaring right to left
- **WHEN** an area's German file declares a right-to-left direction
- **THEN** German still reads left to right

### Requirement: The active language follows areas as they come and go
When an area is registered or taken out, the IDE SHALL re-apply the active language on the UI thread, so the area's
text shows or goes without another language change.

#### Scenario: Registering while a language is active
- **WHEN** an area registers while the IDE is in German
- **THEN** its German text shows, and goes again when the area is taken out

### Requirement: Only a grant in the IDE's source admits an area
The add-in host SHALL refuse a language-pack area unless a grant in the IDE's own source names its owner. A manifest
SHALL NOT grant anything. A grant SHALL name the key families its owner may supply, and SHALL NOT name a family the
consent or trust dialogs read. An area SHALL be read only from the registering code's own assembly. In #3411's phase
2 the Basic provider's grant names the Desktop composition's origin; phase 3 switches it to a first-party signature
with the id `hexide.basic`.

#### Scenario: An owner with no grant
- **WHEN** an add-in no grant names registers an area
- **THEN** it is refused, and the IDE's text is unchanged

### Requirement: An area is refused whole
Before merging anything, the IDE SHALL refuse the whole area for any key outside its grant, not starting `Str.`, held
by the IDE's canonical pack or by another area, or with blank English. It SHALL also refuse it for a language-file key
its own `en.json` lacks, and for a translation whose placeholders differ from its English, or have a width or a format
that English doesn't give them. Each refusal SHALL be logged naming both owners.

#### Scenario: An area that names an IDE key
- **WHEN** an area's English holds `Str.Menu.File` beside keys of its own
- **THEN** none of its keys is added, and the log names the area's owner and the IDE

### Requirement: The user's translations keep what no area holds now
The user's translations SHALL keep an override whose key no area holds when they load, and SHALL save it with the rest
of the language's overrides without applying it. They SHALL place it once an area holding its key registers, and SHALL
keep an override of an area's key again when its area is taken out.

#### Scenario: Saving while the provider is absent
- **WHEN** the user's German file translates a provider key, no area holds it, and the user changes another German string
- **THEN** the saved file still holds the provider key's translation

#### Scenario: The provider registers
- **WHEN** the area that holds that key registers
- **THEN** the user's translation shows in place of the area's

### Requirement: Clearing and resetting leave kept translations on disk
Clearing a language's last applied override SHALL NOT delete a file that still holds kept ones. Resetting a language
SHALL remove what the Translation Editor shows and SHALL leave the kept overrides, which it does not show.

#### Scenario: Resetting German
- **WHEN** the user resets German while its file holds a kept translation
- **THEN** the file holds only that translation afterwards

### Requirement: The Basic provider owns its language-pack area
The Basic provider SHALL ship and register its own language-pack area through its host, and SHALL dispose that
registration with its resources. Moving text between areas SHALL preserve its value, including distribution branding.

#### Scenario: Text belongs to the provider
- **WHEN** the Basic provider initializes
- **THEN** its area SHALL hold property descriptions, project type names, provider project-load messages, Make and VB6
  toolchain messages, the not-implemented runner message, and the Standalone Wayland diagnostic
- **AND** the IDE SHALL retain its startup diagnostic and project-load heading, warning summary and ActiveX-document notice

#### Scenario: Moving provider text preserves the displayed language
- **WHEN** a user selects German with the Basic provider registered
- **THEN** VB6 property descriptions SHALL resolve from the provider's German pack
- **AND** moving the text between areas SHALL preserve its value, including distribution branding

#### Scenario: Standalone has no IDE pack dependency
- **WHEN** Standalone reads its Wayland diagnostic or not-implemented runner message
- **THEN** both SHALL resolve from the provider's English pack embedded in Standalone

### Requirement: Shipped pack guards cover every production area
Every in-tree production area SHALL have every neutral language declared in the manifest. English keys SHALL be disjoint,
and provider keys SHALL stay inside the provider's grant. Source coverage SHALL resolve keys against the union of areas.

#### Scenario: A provider translation loses a key
- **WHEN** a provider neutral pack lacks one of its area's canonical English keys
- **THEN** shipped pack parity SHALL fail, as it does for the shell's area
