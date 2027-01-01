// Topic groups and all-word search adapted from Larik Desktop/HelpView.cs and HelpTopics.cs (MIT).
using Enlight.Plugin.Abstractions;

internal sealed record GuideTopic(string Id, string Group, string Title, string Intro,
    (string Heading, string Body)[] Steps, string Tip, string Keywords = "")
{
    public string SearchText { get; } = string.Join(' ', Group, Title, Intro, Tip, Keywords,
        string.Join(" ", Steps.Select(s => $"{s.Heading} {s.Body}")));
}

internal sealed class HelpGuide
{
    private readonly GuideTopic[] topics;
    public GuideTopic[] Results { get; private set; }
    public GuideTopic? Current { get; private set; }
    public string Query { get; private set; } = "";

    public HelpGuide(string start, IEnumerable<GuideTopic> contributed)
    {
        Results = topics = [.. Topics, .. contributed];
        Current = topics.FirstOrDefault(t => t.Id == start) ?? topics[0];
    }

    // Module prose is inert text. Never interpret HTML, follow links or run a package for help.
    public static GuideTopic FromModule(PluginManifest manifest, HelpTopic topic) =>
        new($"module/{manifest.Id}/{topic.Title}", "Module guides", topic.Title,
            $"{manifest.Name} · {manifest.Version} · {manifest.Publisher}",
            [("From the module author", topic.Markdown)], $"Module ID · {manifest.Id}");

    public void Choose(GuideTopic topic) => Current = topic;

    public void Search(string query)
    {
        Query = query;
        var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        Results = words.Length == 0 ? topics :
            [.. topics.Where(t => words.All(w => t.SearchText.Contains(w, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(t => words.Count(w => t.Title.Contains(w, StringComparison.OrdinalIgnoreCase)))];
        if (words.Length != 0 || Current is null) Current = Results.FirstOrDefault();
    }

    internal static readonly GuideTopic[] Topics =
    [
        new("start", "Getting started", "Your first course",
            "Try a short course with two lessons and a graded question. You can do the whole exercise offline.",
            [
                ("Create a working folder", "On Courses, replace Untitled with Warehouse induction. Choose Use starter course, then choose a parent folder. Enlight creates Warehouse induction.enlight inside it."),
                ("Make it yours", "Expand Safety equipment in the outline. Open its article and block, select the text and change the safety instructions in the middle pane. Pause, and the preview shows them."),
                ("Try the learner’s view", "In the preview on the right, open What should I wear? Go to Marked walkways, answer the question and choose Submit answers. To start over, choose Preview in the toolbar, then Reset attempt."),
                ("Keep your work", "Press Ctrl+S. Wait for Saved in the bottom bar. Close course, then select it under Recent courses to reopen it.")
            ], "Prefer an empty lesson? Choose Create blank course. Select its text in the outline and press Ctrl+K to add more content.", "quick start tutorial beginner new"),
        new("editor", "Getting started", "Find your way around",
            "Choose what to edit on the left, change it in the middle and see the lesson on the right.",
            [
                ("Outline", "Expand a lesson to see its articles. Articles contain blocks, and blocks contain components such as text, images and questions. Select a row to open its editor. Add content inserts at the selection. Right-click a row, or press Shift+F10, to move, duplicate or delete it."),
                ("Live preview", "The selected part has a dashed outline. Click a heading or component to select it. A learner control still performs its action. A link navigates to its destination. To select an embedded activity, click its surround."),
                ("Editor", "Press F2 to edit the title. Changes are kept as you type and the preview follows after a pause. Properties and Completion rules open below. If a value is invalid, correct it or choose Discard invalid edit before moving on."),
                ("Modes", "Edit, Split, Preview and Focus are in the toolbar and Ctrl+K. Preview is for testing as a learner. Focus shows the editor alone; Escape leaves it. Detach preview moves the preview to its own window."),
                ("Commands", "Press Ctrl+K or use the plus beside Course outline. Type part of an action name. Available actions depend on the selection, enabled modules and whether this copy is editable.")
            ], "Drag the pane dividers for more space, or choose Reset layout in Ctrl+K. In a narrow window the outline button shows the outline for a moment. F6 moves between the preview and outline.", "canvas workspace resize navigation"),
        new("save", "Getting started", "Save and recover work",
            "A course is a folder ending in .enlight. Keep the whole folder together, including its media.",
            [
                ("Save a checkpoint", "Ctrl+S saves the current course. Autosaved means Enlight has a recovery copy of recent changes. Press Save when you want to keep that version."),
                ("After an interruption", "Reopen the course and inspect the recovered work. Choose Keep changes and save to retain it. Use last save discards the recovered changes."),
                ("If a write fails", "Check free space and write access, then retry Save. Use Save as to write to another location. Closing again after a discard warning can lose the unsaved edit."),
                ("If the course is read-only", "Close the other writer and reopen the course, or choose Save a copy to work independently. Keep the original until the new copy opens correctly.")
            ], "Removing an item from Recent courses only removes the shortcut. Open course folder finds it again.", "autosave crash backup locked missing restore read only"),
        new("transfer", "Getting started", "Export and import archives",
            "Use an Enlight archive to move editable work between computers. Use Publish when learners need an LMS package.",
            [
                ("Export a backup", "Save, then select Export in the editor toolbar. Choose a destination outside the course folder. Keep the resulting .enlight.zip file intact."),
                ("Restore a copy", "On Courses choose Import archive, select the ZIP and follow the folder prompt. Open the restored lessons and check their images and captions."),
                ("Check optional modules", "Installed packages and device trust stay on the original computer. On the receiving computer, review Modules and install any required versions from a trusted source.")
            ], "An LMS delivery ZIP cannot restore the editable project. Keep the course archive alongside your release records.", "share move computer transfer scorm backup zip"),
        new("structure", "Build lessons", "Arrange lessons and blocks",
            "Use the outline to decide what learners see together and in what order.",
            [
                ("Insert a lesson", "Select a lesson, press Ctrl+K and choose Insert lesson. Give it a title. Insert lesson group creates a group with its first lesson. Move into group organizes an existing lesson."),
                ("Organize a lesson", "Select an article or block, then use Ctrl+K to insert another. Select a block or one of its components to insert text, media or a question."),
                ("Reorder and reuse", "Drag a row’s mark before, after or into a destination. Alt+Up and Alt+Down move the selection. Use Ctrl+K and search Move to lesson for a longer move. Ctrl+D duplicates it."),
                ("Remove a part", "Press Delete. If the action is blocked, clear incoming links and prerequisites first. Keep at least one lesson. Removing a graded question also changes the assessment.")
            ], "Moving preserves references. Use Ctrl+Z outside a text field to undo a structural change.", "outline page section hierarchy delete drag drop copy"),
        new("text", "Build lessons", "Text, columns and accordions",
            "Keep the essential instruction visible. Use expandable sections for extra explanation.",
            [
                ("Format text", "Text is Markdown. Select words and choose Bold, Italic, Link or another command above the text, or press Ctrl+B, Ctrl+I or Ctrl+Shift+K. Each command is one undo step. ## starts a heading, > a quote, > [!WARNING] a callout, and | columns | a table. HTML is shown as typed and images are added as their own component."),
                ("Convert older text", "Text from an earlier version keeps its formatting until you choose Convert to Markdown, look at the result and choose Convert. Undo takes it back."),
                ("Add a disclosure", "Enter a Disclosure heading such as Why does this matter? and fill in Disclosure text under Properties. Expand the heading in the preview."),
                ("Create an accordion", "Select a block and choose Insert accordion from Ctrl+K. Give each section a heading and text. Use Add a section, Move up and Remove to refine the order."),
                ("Compare two items", "Select the block and enable two columns. Check left-to-right reading order on a wide screen and the single-column layout at 360 px.")
            ], "Enlight displays text formatting without executing HTML. Check the preview after pasting content.", "markdown rich text formatting layout lists"),
        new("search", "Build lessons", "Search and replace",
            "Find a term across lessons, inspect each match and replace the ones you choose.",
            [
                ("Find", "Press Ctrl+Shift+F, or choose Search and replace from Ctrl+K. Type the words. Narrow by kind of content or to this lesson."),
                ("Review", "Each match shows the words around it. Clear its box to leave it alone, or choose Go to."),
                ("Replace", "Type the replacement and choose Replace. Use Undo once to return every match.")
            ], "IDs, answer keys, settings, code and link addresses are never changed.", "find replace bulk edit term"),
        new("exchange", "Build lessons", "Import and export Markdown",
            "Turn an existing manual into lessons, or write the course out as Markdown.",
            [
                ("Import", "Press Ctrl+K and choose Import a Markdown document or a folder. Check the outline and the notes, then choose Import."),
                ("Shape the outline", "## starts a lesson, ### an article and a horizontal rule a block. An image on its own line becomes an image component."),
                ("Export", "Choose Export as Markdown and a folder. Read the message for what Markdown cannot hold.")
            ], "An import adds lessons and changes nothing else. One undo removes them.", "markdown import export manual migrate"),
        new("health", "Build lessons", "Course Health",
            "See what is wrong or missing in one place and go straight to it.",
            [
                ("Open it", "Press Ctrl+K and choose Course Health. Errors come first, then warnings, grouped by lesson."),
                ("Put it right", "Choose Go to it and make the change. Open Course Health again to see what is left."),
                ("Check again", "Choose Check again to rerun the publishing check, for example after choosing another target under Publish.")
            ], "Publishing checks the course whether or not this module is on.", "health check problems broken missing validation review"),
        new("coursetemplates", "Build lessons", "Course templates",
            "Start new courses from an approved structure, theme and assessment policy.",
            [
                ("Save", "Open the approved course, press Ctrl+K and choose Save course as template."),
                ("Create", "On the courses page, enter a course name and choose Create from template."),
                ("Check", "Read any notice about missing modules before you create, and open Course Health afterwards.")
            ], "Each course is independent. Changing the template's source changes nothing made from it.", "course template reuse start structure theme"),
        new("html5", "Build lessons", "Publish a website",
            "Deliver a course as a static site when there is no LMS.",
            [
                ("Build", "Open Publish, choose Web server, no LMS, check the course and publish."),
                ("Host", "Unpack the ZIP on a web server and open index.html from the server, not from the folder."),
                ("Know the limit", "Progress stays in the learner's browser. Nobody else sees completion or scores.")
            ], "Test the site on the server you will use before sharing its address.", "html5 static website offline publish no lms"),
        new("history", "Build lessons", "Version history",
            "Name a version of the course, see what changed since and go back to it.",
            [
                ("Save", "Press Ctrl+K, choose Version history, name the version and choose Save version."),
                ("Compare", "Choose Compare to read what restoring would change."),
                ("Restore", "Choose Restore and confirm. The course as it is now is saved as a version first.")
            ], "Versions are apart from autosave recovery and are not carried by Save as or an archive.", "version history checkpoint restore compare revision"),
        new("banks", "Assessment", "Question banks",
            "Ask each learner some of the questions on a topic, and the same ones when they retry.",
            [
                ("Grade", "Mark each question as graded under its Completion rules."),
                ("Group", "Press Ctrl+K, choose Question banks and give questions a Topic. Choose Set."),
                ("Draw", "Enter how many to draw from each topic and choose Set the draw. A bank needs at least that many.")
            ], "A retry and a resumed attempt keep the same questions. A new attempt draws again.", "question bank random draw pool topic assessment"),
        new("interactions", "Build lessons", "Interactive components",
            "Select a lesson or block, then choose Add content. You can turn each interaction on or off under Modules.",
            [
                .. InteractionTool.All.Select(t => (t.Title, t.Instructions)),
                ("Completion", "Choose Required to complete and finishes it to track the interaction. Sorting and sequencing allow retries and do not affect assessment scores.")
            ], "Use Course Health to find incomplete configurations before publishing.", "compare downloads checklist reveal diagram zones sequence chart"),
        new("media", "Build lessons", "Images, video and captions",
            "Library shows the files in this course, their uses and the lessons where they appear.",
            [
                ("Collect assets", "Open Library, then Asset sources. Choose an icon or enter the creator, source and license for a local file. Add a copy to the course and include any required credits in the lesson."),
                ("Reuse a team layout", "Open Shared libraries and choose a team folder. Save a block template first to share it. Compare the revisions and pin one to work offline. Insert the pinned copy into a lesson. Existing copies stay unchanged."),
                ("Place a file", "Select a block or component. Press Ctrl+K and choose Insert image, Insert audio or Insert video. For a file already in Library, select Insert beside it."),
                ("Describe an image", "In Description (alternative text), explain what the learner needs to know. Use Decorative only if the image adds no information. A visible caption can give extra context."),
                ("Make media accessible", "Select audio or video and fill in Transcript. Select Choose a caption file to attach timed WebVTT (.vtt) captions. Play the clip and check the timing and wording."),
                ("Replace carefully", "Library → Replace changes every use of that file. Check usage before removing a file. Unlinking can remove the component that displays it.")
            ], "If Library is missing, check Media library, Block templates, Asset sourcing and Shared libraries in Modules. Safe mode pauses these tools.", "photo picture sound mp4 png jpg webp mp3 wav subtitles alt text import"),
        new("hotspots", "Build lessons", "Image hotspots",
            "Mark places on a picture. Learners open a place from its number on the picture or from the list under it.",
            [
                ("Insert", "Select a block. Press Ctrl+K, choose Insert image hotspots and pick the picture."),
                ("Place", "Choose Place by click for a place, then click the picture. Or type how far across and down it is, from 0 to 100."),
                ("Explain", "Give each place a name and a text, and describe the whole picture in Description. The list must say everything the picture does.")
            ], "To require every place, set Completion rules to open. If the command is missing, check Image hotspots in Modules.", "diagram label marker explore picture hotspot"),
        new("references", "Build lessons", "Pictures and references in text",
            "A text component can show a picture kept with the course and point to another activity of the lesson.",
            [
                ("Picture", "Select a text component. Choose Add picture to text, then replace the words between the square brackets with what the picture shows."),
                ("Activity", "Choose Refer to an activity and pick one. Learners get a button that takes them to it."),
                ("Check", "A missing picture or activity is listed under Course Health and stops publishing until it is fixed.")
            ], "If the buttons are missing, check References in text in Modules.", "image inline asset component directive link"),
        new("timing", "Build lessons", "Narration and timed captions",
            "Record narration, cut and level it, and write captions against its time.",
            [
                ("Record", "Press Ctrl+K and choose Record narration. Choose it again to stop. A selected audio component takes the new recording; otherwise one is added."),
                ("Find a moment", "Select audio or video. Move in Position in the file with Left and Right, with Shift for tenths. Space plays and stops."),
                ("Caption", "Choose Add a caption here, type the words and set Start here and End here. Choose Save captions."),
                ("Edit sound", "For WAV sound, set Keep from and Keep to and choose Trim, or normalize the loudness. Captions move with a trim.")
            ], "Recording uses the default microphone. MP3 length is not read, so its caption times are not checked.", "microphone voice record trim normalize webvtt vtt scrub"),
        new("interactive", "Build lessons", "Interactive video",
            "A video that stops for a practice question, a note or a link to a lesson.",
            [
                ("Insert", "Select a block. Press Ctrl+K, choose Insert interactive video and pick an MP4 file. Add a transcript and captions."),
                ("Add stops", "Choose Add a question, Add a note or Add a link. Type the time, a heading and, for a question, one choice a line with * before each correct one."),
                ("Require", "Under Completion rules choose completed to require the questions, or ended to require the whole video.")
            ], "Questions are never scored. A learner cannot seek past an unanswered one, and every stop is also listed under the video. The editor's preview plays no video.", "video question cue pause timed stop"),
        new("images", "Build lessons", "Edit an image",
            "Cut, turn, resize and compress a component’s picture.",
            [
                ("Open", "Select an image or hotspot activity and choose Edit the image."),
                ("Change", "Give what to cut from each side, a turn, a widest size and PNG or JPEG. Estimate the size to see the result."),
                ("Apply or revert", "Apply makes a new file for this component only. Use the original again brings the first picture back.")
            ], "The original stays in the library. Check hotspot places after cutting or turning.", "image crop rotate resize compress picture"),
        new("compare", "Build lessons", "Compare preview widths",
            "See phone, tablet and desktop widths side by side.",
            [
                ("Open", "Run Compare preview widths from the commands."),
                ("Try", "Use any of the three as a learner. Each keeps its own answers."),
                ("Check", "A red line says when a lesson is wider than the screen. Switch theme to compare light and dark.")
            ], "Widths are drawn to fit, so text looks smaller than on the device.", "preview phone tablet desktop responsive overflow"),
        new("consistency", "Build lessons", "Editorial consistency and writing check",
            "Find duplicate titles, unfinished text, words written two ways, spelling and term choices.",
            [
                ("Consistency", "Run Editorial consistency and go to each finding. Web links are only checked when you ask."),
                ("Writing", "Run Check writing, choose the language and press Check. Accept a suggestion, or dismiss it."),
                ("Dictionary", "Add course words one per line, and terms as avoid => use. They are kept with the course.")
            ], "Code and web addresses are skipped. Grammar is limited to repeated words, spacing and your terms.",
            "spelling grammar terminology consistency links duplicate"),
        new("assessment", "Assessment", "Design the assessment",
            "Weights, partial credit, choice order, a time limit and boundary scores.",
            [
                ("Open", "Run Design the assessment after marking questions as graded."),
                ("Set", "Choose partial credit, shuffled choices, minutes and extra time, and the points of each question."),
                ("Check", "Read the boundary scores to see what passes before publishing.")
            ], "Time counts only while the course is open and visible. It is kept by the learner's browser, so it is no proctoring.",
            "assessment points weight partial credit timer shuffle hint simulate"),
        new("handout", "Build lessons", "PDF handouts",
            "Export the course to print, with or without answers.",
            [
                ("Choose", "Run Export a learner handout, or Export an instructor copy."),
                ("Save", "Pick where to save the PDF."),
                ("Check", "Video, audio and interactive activities are described in place. Read the pages before handing them out.")
            ], "A learner handout holds no answer keys. Scripts that need complex shaping, such as Arabic, may not print correctly.",
            "pdf print handout instructor export"),
        new("translation", "Build lessons", "Translate a course",
            "Write a translation beside the original, and see what is missing or out of date. Enlight does not translate by itself.",
            [
                ("Start", "Open the original, press Ctrl+K and run Translate the course. Enter both languages and choose Start a translation. It opens as a course of its own, and the original stays as it is."),
                ("Translate side by side", "The original is on the left. Type the translation on the right, and it is saved as you type. Choose a lesson, or Needs work to see only what is left. For a name or code that does not change, choose Same in both languages."),
                ("Keep it up to date", "When the original changes, open the translation and run Translate the course again. Changed texts are marked Outdated and show what they said before. Update the translation, or choose Still correct."),
                ("Link an earlier copy", "For a copy made with Save as, choose Choose the original. Texts that already differ count as translated. Do the same if the original was moved."),
                ("Use a translator", "In the translated copy, Export XLIFF writes a file for a translation tool. Import the returned file there. Out-of-date texts and lost placeholders are named and left alone.")
            ], "A part added to the original later is marked Not in the translation. Add it to the translation in the editor. The player's buttons follow the course language, which the translation sets for you. The course title and media files are not translated.",
            "translate xliff language localise multilingual bilingual side by side compare outdated"),
        new("review-comments", "Build lessons", "Offline review",
            "Comment on parts, approve a revision and exchange the file.",
            [
                ("Comment", "Select a part, run Review comments and write what should change."),
                ("Exchange", "Export the file and send it. Importing the same file twice adds nothing."),
                ("Close", "Resolve each comment. One on a removed part can be moved to another.")
            ], "Comments and names are never published.", "review comments approval feedback reviewer"),
        new("clipboard", "Build lessons", "Copy between courses",
            "Take a lesson, section, block or activity into another course.",
            [
                ("Copy", "Select the part and run Copy to the course clipboard."),
                ("Check", "In the other course, run Paste from the course clipboard. Missing modules and lost links are listed first."),
                ("Paste", "Paste after the selection. One undo takes it back.")
            ], "Graded marks and module trust are not copied.", "copy paste clipboard between courses reuse"),
        new("question-import", "Assessment", "Import questions",
            "Bring questions in from CSV, Moodle XML or QTI 2.x files.",
            [
                ("Choose", "Run Import questions and choose the file."),
                ("Read", "Check what will be added and why anything is left out."),
                ("Add", "They become graded questions on a new lesson, with points and topics where the file has them.")
            ], "Pictures, partial scores and penalties are not imported.", "import csv moodle qti gift questions bank"),
        new("screen-video", "Build lessons", "Screen recording and video",
            "Record the screen, cut a video and choose its first picture.",
            [
                ("Record", "Run Record the screen, then Start. Everything on the main screen is recorded, so close what is private."),
                ("Cut", "On a selected video set Keep from and Keep to, make the trimmed copy, watch it and then use it or cancel."),
                ("Poster", "Move to a position and use that picture as the poster.")
            ], "A recording has no sound, up to ten minutes. A cut starts at the last key frame before your time.",
            "screen capture record video trim cut poster"),
        new("inspection", "Build lessons", "Inspect a package",
            "Read a built ZIP back before uploading it.",
            [
                ("Open", "On the Publish page choose Inspect this package beside a build, or Choose a ZIP."),
                ("Read", "Check the manifest, launch page, missing or unlisted files, network addresses, runtime calls and how much progress can need."),
                ("Test", "Upload to a staging course and follow the checklist. Inspection runs nothing and proves nothing about your LMS.")
            ], "Fix a warning in the course or the target, then build again.", "package zip manifest scorm inspect upload"),
        new("statistics", "Build lessons", "Course statistics",
            "Words, reading time, sound and video length and practice time.",
            [
                ("Open", "Press Ctrl+K and choose Course statistics."),
                ("Read", "See the whole course first and then each lesson. The page states what it assumes."),
                ("Compare", "Look for lessons far longer than the rest, and for required practice a learner may not expect.")
            ], "Transcripts and descriptions are not counted, and MP3 lengths cannot be read.", "statistics word count duration reading time"),
        new("accessibility", "Build lessons", "Accessibility review",
            "Automatic findings, what needs your judgment and checks to make by hand.",
            [
                ("Open", "Press Ctrl+K and choose Accessibility review."),
                ("Fix", "Choose Go to item beside a finding. Enlight checks descriptions, captions, transcripts, heading levels, link text and theme contrast."),
                ("Check by hand", "Read each description and caption against what it describes, then tick each check you have made in the built course.")
            ], "A review with nothing to report does not show that the course meets WCAG.", "accessibility wcag screen reader contrast keyboard zoom motion alt"),
        new("question-types", "Build lessons", "More question types",
            "True or false, typed answers, gaps, sorting, matching, ordering, image questions and surveys.",
            [
                ("Insert", "Choose the type from Add content. Each starts with an example to write over."),
                ("Write", "Type the question, then the answers as lines in the form shown above the box."),
                ("Grade", "Mark it as graded to count it in the score. A survey is never scored.")
            ], "Typed answers count only when they match your list, ignoring capitals and spare spaces unless you add case: exact. Nothing is marked by a person.",
            "true false short numeric blanks categorize matching ordering survey likert image question"),
        new("brand-kits", "Build lessons", "Appearance and brand kits",
            "Appearance is how this course looks. A brand kit is a ready-made look that fills in the Appearance settings in one step.",
            [
                ("Start from a kit", "Open Course → Appearance. Under Brand kit, choose Light kits, Dark kits or Saved kits, then a card. Each card is drawn in the kit's own colours, typeface and spacing. The one in use has a tick."),
                ("See what it changes", "A kit sets the theme, typeface, spacing and colours. A saved kit with a logo sets the logo too. Otherwise the course keeps its own. The cover, certificate and everything else under Learner options never change."),
                ("Adjust the look", "Change any setting under Adjust the look. It affects this course only. Once the look differs from every kit, the page says it is your own. Choose the kit again to go back to it."),
                ("Save your own kit", "Under Save as a brand kit, type a name and choose Save this look. It then appears under Saved kits in every course on this device. Saving under the same name replaces the kit.")
            ], "A course takes a copy of the kit. Replacing or removing a kit later leaves the courses that used it as they are. Undo does not take back a change of look.",
            "brand kit theme palette appearance typeface font spacing colour color logo dark light gallery"),
        new("learner-options", "Build lessons", "Language, cover, certificate and progress",
            "Learner options in Course settings decide what the course offers its learners. Brand kits leave them alone.",
            [
                ("Choose the language", "Under Course language, choose the language the course is written in, or type a code such as pt-BR. The player's buttons and messages change to it, and published pages are marked with it. The player speaks English, French, Spanish, German, Portuguese, Indonesian and Arabic. In any other language its buttons stay English."),
                ("Show progress", "Clear Show the learner's progress to leave the progress bar out of the course."),
                ("Add a cover", "Choose a cover picture and say what it shows. It appears above the first lesson."),
                ("Offer a certificate", "Turn on the printable certificate. It appears when the learner completes, and passes if the course is graded.")
            ], "A certificate is made by the learner's browser and verifies nothing. Options for search, notes and question reporting appear here while their modules are on.",
            "cover picture certificate print progress bar learner options"),
        new("sequences", "Build lessons", "Timelines and processes",
            "Show events in date order, or walk a learner through steps.",
            [
                ("Insert", "Choose Insert timeline or Insert process steps from Add content."),
                ("Write", "Add events or steps in order. For a timeline write the date, a | and the name."),
                ("Complete", "A process can require that every step is visited.")
            ], "A timeline is read as an ordered list. Neither takes pictures per step yet.", "timeline process steps procedure history"),
        new("catalog", "Tools and support", "Course catalog",
            "Find a course and see which are due for review.",
            [
                ("Open", "Choose Course catalog on the Courses screen or from the command palette."),
                ("Fill", "Courses you open are listed. Add a folder of courses to list the rest, then note owner, tags, language, status and review date."),
                ("Find", "Search, or show one status, overdue reviews or folders that are missing.")
            ], "Notes are kept on this device only. The catalog never edits a course and nothing in it is published.",
            "catalog library courses tags owner review status"),
        new("module-profiles", "Tools and support", "Module profiles",
            "Keep your new-course module choices under a name.",
            [
                ("Save", "On Modules, choose what new courses start with, name the profile and choose Save current choices."),
                ("Apply", "Choose Apply. Read what will change and which modules are missing here, then confirm or cancel."),
                ("Share", "Export writes a file that another device can import. Importing changes nothing until you apply it.")
            ], "A profile carries no permissions, trust, blocks or keys, and changes no existing course.", "profile preset defaults share"),
        new("carousel", "Build lessons", "Carousel",
            "Show captioned items one at a time, each with a picture if you like.",
            [
                ("Insert", "Choose Insert carousel from Add content."),
                ("Write", "Give each item a caption and text. Add a picture and say what it shows."),
                ("Browse", "A learner uses Previous and Next, or the arrow keys, and sees which item they are on. Nothing moves on its own.")
            ], "A carousel holds up to 30 items. It can require that every item is seen.", "carousel gallery slides pictures"),
        new("glossary", "Build lessons", "Glossary",
            "Define terms once and let learners open them from the text.",
            [
                ("Insert", "Choose Insert glossary and add each term with its definition."),
                ("Linking", "Each term is marked where it first appears in a lesson’s text. Nothing has to be linked by hand."),
                ("Read", "A learner opens a definition and closes it again without losing their place.")
            ], "A term is matched as a whole word, ignoring capitals. Other forms of the word are not matched.",
            "glossary term definition vocabulary"),
        new("scenarios", "Build lessons", "Branching scenarios",
            "Let a learner decide and see where it leads.",
            [
                ("Insert", "Choose Insert a scenario from Add content. It starts with a small example."),
                ("Write", "Start each step with # and a name, then its text, then a line -> what they do => step name. A step with no choices is an ending."),
                ("Check", "Read the paths under the box. Every step must be reachable and able to reach an ending.")
            ], "Nothing is scored. Reaching any ending can complete it.", "branching scenario decisions paths story"),
        new("course-map", "Assessment", "Course map",
            "See what waits for what, note each lesson’s objective and find gaps.",
            [
                ("Open", "Run Course map from the commands."),
                ("Order", "Tick what a lesson waits for. A circle or a lock that could never open is refused."),
                ("Cover", "Write an objective for each lesson and read the gaps listed at the top.")
            ], "Objectives are notes for authors and are not published.", "map prerequisites objectives coverage paths"),
        new("learner-tools", "Build lessons", "Learner tools",
            "Offer search, bookmarks and personal notes in the published course.",
            [
                ("Turn on", "In Course settings, under Learner options, tick Offer search, bookmarks and notes."),
                ("Use", "A learner opens Tools to search the course, mark lessons and write notes."),
                ("Keep", "They stay in that browser only. The learning system never receives them, and clearing the browser loses them.")
            ], "Where the browser refuses storage, they last until the page is closed.", "search bookmark notes learner tools"),
        new("flashcards", "Build lessons", "Flashcards",
            "Cards to turn over, mark as known and go through again.",
            [
                ("Insert", "Press Ctrl+K and choose Insert flashcards."),
                ("Fill", "Write each card's front and back. Add, move or remove cards below the fields, up to 100."),
                ("Require", "Under Completion rules choose completed to require every card to be turned.")
            ], "Marks are the learner's own and are never scored.", "flashcard cards memorise revise"),
        new("tabs", "Build lessons", "Tabs",
            "Labelled panels, one showing at a time.",
            [
                ("Insert", "Press Ctrl+K and choose Insert tabs."),
                ("Fill", "Give each tab a heading and its text. Add a tab, move one up or remove it below the fields."),
                ("Require", "Under Completion rules choose open to require every tab.")
            ], "Learners move between tabs with the arrow keys, Home and End, and return to the one they left.", "tab panel"),
        new("templates", "Build lessons", "Reuse block templates",
            "Save an independent copy of a block or an article’s blocks on this device.",
            [
                ("Save a pattern", "Select a block or article. Open Library, enter a Template name and choose Save as a template. Review any references that point outside the selection."),
                ("Use the pattern", "Select a destination, open Library, search by name or content and choose Insert. If a dependency is missing, cancel and check Modules before trying again."),
                ("Customize the copy", "Change a title or replace content in the inserted copy. Internal links follow the new parts. Check links to anything outside the template separately.")
            ], "Deleting a template leaves existing copies in courses. Templates live on this device, so export the course when handing off work.", "library duplicate reuse"),
        new("quiz", "Assessment", "Write a quiz question",
            "Use practice for feedback and graded questions for the assessment score.",
            [
                ("Add a question", "Select a block. Press Ctrl+K, choose Insert question and type a clear prompt. Enter at least two different choices."),
                ("Set the answer key", "Tick Correct beside the right choice. For a multiple-response item, enable Several answers are correct and mark every correct choice. Only the exact set earns the point."),
                ("Explain the result", "Fill in the feedback for correct and incorrect answers under Properties. Under Completion rules, leave Graded off for practice or turn it on to include this question in the assessment."),
                ("Check both paths", "In preview, try a wrong response and the correct one. Use Check answer for practice and Submit answers for the graded assessment.")
            ], "If Submit answers is unavailable, check that every graded question has a response and that attempts remain.", "test exam options checkbox radio multiple choice feedback"),
        new("course", "Assessment", "Completion and scoring",
            "Completion tracks required work. Passing tracks the best assessment result. A learner can pass before finishing a required activity.",
            [
                ("Find your way around Course settings", "Course checks lists problems. Completion and score sets how the course is passed. Learner options sets what learners are offered. Appearance sets the look, starting from a brand kit. See Appearance and brand kits for the last one."),
                ("Choose what counts", "Select an activity and open Completion rules. Turn on Required to complete and choose when it counts, if options appear. Check that learners can reach it."),
                ("Set the pass mark", "Mark the questions to score as Graded. Open Course, review Completion and score, enter a percentage and choose Set the pass mark. Choose the number of submissions allowed."),
                ("Rehearse a retry", "With five graded questions, 80% and two submissions, get three right for 60%. Choose Try again and get four right for 80%. The best score counts."),
                ("Check a course without a quiz", "Leave every question ungraded and choose required activities. Review Course checks for anything that prevents completion.")
            ], "Before publishing, confirm that the listed graded questions, required work and attempts match the instructions learners receive.", "threshold progress attempts assessment points failed passed grade retry"),
        new("links", "Assessment", "Links and prerequisites",
            "A link offers a route to another lesson. A prerequisite controls when a learner can enter a part.",
            [
                ("Offer a link", "Select the source part and open Properties. Under Offers a button that goes to, tick the destination lesson. Try the link in preview."),
                ("Require earlier work", "Select the part to lock, open Completion rules and choose which earlier lesson must be completed. Give learners a clear route to the required activity."),
                ("Repair a blocked route", "Open Course and review Course checks. Choose Go to it for the affected part. Remove any requirement that depends on itself through another lesson.")
            ], "In Preview mode, choose Reset attempt to check the route as a new learner. An earlier attempt may already have unlocked the destination.", "navigation circular locks unreachable gate"),
        new("preview", "Review and deliver", "Preview and resume",
            "The preview runs a local learner attempt. Choose Preview in the toolbar to test at full width.",
            [
                ("Use learner navigation", "Press F6 to enter preview. Open Menu and choose a lesson, or use the learner navigation buttons. Escape closes the menu. F6 returns to the editor."),
                ("Compare layouts", "Use Width to switch between Fit, Mobile (360 px), Tablet (768 px) and Desktop (1280 px). A wider choice than the pane scrolls. Check lists, media, columns and long answer choices."),
                ("Resume an attempt", "In Preview mode or the detached window, answer part of a quiz and choose Suspend, then Resume. Verify the previous answers and progress. Reset attempt starts over without deleting authored content. Changing mode keeps the attempt."),
                ("Style the course", "Open Course → Appearance to choose a brand kit or change the theme, typeface, spacing, colors or logo. The progress display is under Learner options. Check contrast warnings and preview the result.")
            ], "Preview is local. Check scoring and resume again in your actual learning management system (LMS).", "mobile phone branding theme colour reset"),
        new("access", "Review and deliver", "Accessibility review",
            "Check what a learner can understand and operate without a mouse.",
            [
                ("Find missing information", "Open Course → Accessibility review. Choose Review in editor to inspect a flagged description, heading, caption or transcript. Review contrast under Appearance."),
                ("Inspect reading order", "In the outline, enable Show reading and focus order. R marks headings and activities. T marks possible keyboard stops. Check each preview width."),
                ("Test the actual controls", "Enter preview with F6. Use Tab and Shift+Tab in both directions. Check visible focus, keyboard operation and screen reader names. Test inside embedded activities separately.")
            ], "The overlay is an editor aid. It cannot judge whether an alternative description is useful or predict every browser’s tab order.", "a11y WCAG NVDA voiceover contrast keyboard focus"),
        new("publish", "Review and deliver", "Publish a SCORM package",
            "Ask your LMS administrator which edition and upload size the destination accepts.",
            [
                ("Choose a target", "Save, then open Publish. Generic SCORM LMS offers SCORM 1.2 and SCORM 2004 4th Edition when enabled. The built-in Moodle activity preset accepts 1.2 only."),
                ("Run the checks", "Select the edition or editions and choose Check the course. Follow Go to it to repair errors. Review each warning and acknowledge it only if you accept the impact. Run the checks again after edits."),
                ("Build the ZIP", "Choose Publish… and select an output folder outside the course. Check each edition’s result. The ZIP is for the LMS. Keep the adjacent report for your records."),
                ("Try a staging course", "Upload the intact ZIP to a test course. Launch as a learner, suspend midway, relaunch and submit. Verify completion, grade and retry behavior in the LMS.")
            ], "If Publish is hidden, enable a SCORM publisher in Modules and leave safe mode. Export produces an editable backup instead.", "zip upload manifest delivery export moodle 4th edition"),
        new("updates", "Review and deliver", "Update a live course",
            "A successful build only creates files. Enlight needs to know which version is actually deployed.",
            [
                ("Record the live release", "Open Publish. Under Releases of this course, find the build that you uploaded and choose This one is deployed."),
                ("Compare a new build", "Choose the target and Check the course. Review changes to bookmarks, questions and scoring. Removing a bookmarked lesson can affect learners who return."),
                ("Protect previous attempts", "Keep the earlier ZIP and report. Test an existing suspended attempt in staging. If the new course needs a separate identity, use Save as a new course before publishing it.")
            ], "Use Add this target for a specific LMS version and size limit. Mark it Tested today only after testing on that system.", "release baseline redeploy tracking replacement update history"),
        new("modules", "Tools and support", "Choose built-in modules",
            "Built-in tools can be switched independently: Media library, Block templates, Appearance editor, Markdown editing and the publishers among them.",
            [
                ("Change one course", "Open Modules from the editor. Tick or clear This course beside a tool. Check affected parts and publishing targets before confirming. Cancel to leave the course unchanged."),
                ("Set future defaults", "Open Modules and tick New courses beside the tools that future blank and starter courses start with. Restore new course defaults ticks them all. Existing and imported courses keep their choices."),
                ("Manage this device", "Block overrides a course request on this device. Allow removes the block. Check This course separately."),
                ("Troubleshoot missing tools", "If safe mode is on, close the course, clear Safe mode for this session on Courses and reopen. Turning off both publishers still lets you author, preview and export.")
            ], "Settings for future courses do not remove device blocks. Check both when a tool is missing.", "defaults disabled unavailable settings plugin"),
        new("packages", "Tools and support", "Install a plugin safely",
            "A course can refer to a package without installing or trusting it. Review the source and requested access first.",
            [
                ("Verify the publisher", "Obtain the package and confirm the publisher’s public key independently. Under Modules → Trusted publishers, enter the name and use Add public key to select the .pem file."),
                ("Install and select", "Choose Install a package and select the .enlplugin file. Open the course, find the module and choose Use for the required version. Review dependencies before confirming."),
                ("Review access", "An unfamiliar course opens with package code restricted. Choose Trust this course only after review. Approve only the permissions you need. A changed version can require fresh approval."),
                ("Use the extension", "Press Ctrl+K and search for its command or Insert followed by the activity name. If the module provides help, find it under Module guides here.")
            ], "A missing activity can remain in the course while you edit elsewhere. Restore the pinned package before publishing. Never approve an unknown package just to clear a warning.", "extensions developer signature install permission course.read locked checksum trust restricted"),
        new("keys", "Tools and support", "Keyboard shortcuts",
            "Use these shortcuts in the editor. Inside a text field, editing keys act on the text.",
            [
                ("F1   ·   Esc", "Open Help. Press Esc to return to the previous screen. In the learner preview press F6 to return to the editor."),
                ("Ctrl+K   ·   Ctrl+S", "Find a command or insert content. Save the current course."),
                ("Arrow keys   ·   F2", "Up and Down select outline rows. Right expands or enters a row. Left collapses it or selects its parent. F2 focuses the title."),
                ("Alt+Up / Alt+Down   ·   Ctrl+D   ·   Delete", "Move a part, duplicate it or delete it. Select the outline before using these keys."),
                ("Ctrl+Z   ·   Ctrl+Y", "Undo and redo. Inside a field, Ctrl+Z undoes typing. Move to the outline for structural undo."),
                ("F6   ·   Tab / Shift+Tab", "Move between editor and preview. Tab moves forward through controls and Shift+Tab moves back."),
                ("Shift+F10   ·   Esc", "Open the outline actions for the selected row. Escape closes a menu, then the temporary outline, then Focus mode.")
            ], "In Help, press Ctrl+F to focus search. Type words such as quiz score or missing module. Press Enter to read the first match.", "hotkeys shortcuts keys commands"),
        new("fix", "Tools and support", "Troubleshooting",
            "Start with the message in the bottom bar or Course checks. Save a copy before changing a course you need to recover.",
            [
                ("My change won’t save", "Check the editor for invalid entries, including missing titles and incomplete choices. The bottom bar names the problem. Correct it and save again. If the folder is unavailable, use Save as on a writable drive."),
                ("The preview is blank", "Check the bottom preview status. Save and reopen. If a module fails, reopen in safe mode and check its version and permissions."),
                ("A learner cannot finish", "Reset the attempt in Preview mode. Check required activities and prerequisite loops. Try every answer path and confirm the pass mark and submission limit in Course."),
                ("The LMS rejects the ZIP", "Confirm the SCORM edition, file size and upload target. Use the ZIP produced by Publish without nesting it in another folder. Review the build report and try a staging launch.")
            ], "When asking for help, include the action, error message, app version and target edition. Remove learner details and private paths.", "error failure support crash repair problem stuck hidden unavailable")
    ];
}
