using System.Text.Json;
using Enlight.Application;
using Enlight.Contracts;

/// <summary>
/// The one call the editor makes into the preview page. The course goes through the same learner projection
/// as a delivery package, so the preview never holds author-only data.
/// </summary>
internal static class PreviewScript
{
    private const string Player = "https://player.enlight.invalid";

    /// <summary>
    /// Run in the player's frame. The first call starts listening for clicks, and each call returns the ID of the
    /// part clicked since the last one, or null. Links between parts navigate and select nothing.
    /// </summary>
    public const string Pick = """
        (()=>{if(!window.enlightPick){const p=window.enlightPick={id:null};document.addEventListener('click',e=>{
        if(!(e.target instanceof Element)||e.target.closest('.enl-links'))return;
        const n=e.target.closest('[data-node],[data-part]');if(n)p.id=n.dataset.node??n.dataset.part},true)}
        const id=window.enlightPick.id;window.enlightPick.id=null;return id})()
        """;

    /// <summary>
    /// Outlines the selected part without moving focus, and scrolls to it only when the selection changes. The
    /// scroll position is kept when the player loads again after an edit. Null removes the outline.
    /// </summary>
    public static string Mark(Guid? node) =>
        "(()=>{const id=" + (node is { } n ? $"'{n}'" : "null") + ";" + """
        const s=sessionStorage;
        if(window.enlightTop===undefined){window.enlightTop=Number(s.getItem('enl-top'))||0;
        addEventListener('scroll',()=>s.setItem('enl-top',String(scrollY)),{passive:true})}
        if(!document.querySelector('[data-node]'))return;
        if(window.enlightTop){scrollTo(0,window.enlightTop);window.enlightTop=0}
        const want=id&&document.querySelector(`[data-node="${id}"],[data-part="${id}"]`);
        for(const el of document.querySelectorAll('[data-enl-mark]'))if(el!==want){
        el.removeAttribute('data-enl-mark');el.style.outline=el.style.outlineOffset=''}
        if(!want)return;
        want.setAttribute('data-enl-mark','');want.style.outline='2px dashed #2553c9';want.style.outlineOffset='3px';
        if(s.getItem('enl-mark')!==id){s.setItem('enl-mark',id);want.scrollIntoView({block:'nearest'})}})();
        """;

    /// <summary>Shows the learner testing controls, or hides them while authoring.</summary>
    public static string Testing(bool on) => $"window.enlightPreview.testing({(on ? "true" : "false")})";

    // This code is injected by the native editor only. Keep controls and the tab sequence untouched.
    public const string Review = """
        (() => {
          if (window.enlightReview) return;
          const layer = document.createElement('div');
          layer.setAttribute('aria-hidden','true');
          layer.id = 'enlight-order';
          layer.style.cssText = 'position:fixed;inset:0;pointer-events:none;overflow:hidden;z-index:2147483647';
          document.body.append(layer);
          let frame = 0;
          const draw = () => {
            frame = 0;
            const badges = [];
            function mark(selector, prefix, color) {
              let order = 0;
              for (const el of document.querySelectorAll(selector)) {
                if (el.closest('[inert],[hidden]') || !el.checkVisibility({visibilityProperty:true})) continue;
                if (prefix === 'T' && (el.tabIndex < 0 || el.matches(':disabled'))) continue;
                const r = el.getBoundingClientRect();
                if (!r.width || !r.height) continue;
                ++order;
                if (r.bottom < 0 || r.top > innerHeight) continue;
                const badge = document.createElement('span');
                badge.textContent = prefix + order;
                const left = prefix === 'R' ? r.left : r.right - 32;
                badge.style.cssText = 'position:absolute;font:700 12px/18px system-ui;padding:0 4px;border:1px solid white;border-radius:4px;color:white;background:' + color;
                badge.style.left = Math.max(0, Math.min(innerWidth - 38, left)) + 'px';
                badge.style.top = Math.max(0,r.top - 9) + 'px';
                badges.push(badge);
              }
            }
            mark('main h2,main h3,[data-node]', 'R', '#005763');
            mark('button,input,select,textarea,a[href],summary,iframe,[controls],[tabindex]', 'T', '#6832a2');
            layer.replaceChildren(...badges);
          };
          const schedule = () => { if (!frame) frame = requestAnimationFrame(draw); };
          const observer = new MutationObserver(changes => {
            if (changes.some(c => !layer.contains(c.target))) schedule();
          });
          observer.observe(document.body,{subtree:true,childList:true,attributes:true});
          const resize = new ResizeObserver(schedule);
          resize.observe(document.body);
          addEventListener('scroll',schedule,true);
          addEventListener('resize',schedule);
          window.enlightReview = () => {
            observer.disconnect(); resize.disconnect(); cancelAnimationFrame(frame);
            removeEventListener('scroll',schedule,true); removeEventListener('resize',schedule);
            layer.remove(); delete window.enlightReview;
          };
          draw();
        })();
        """ + Pick;

    /// <summary>Says on the page when something on it is wider than the screen.</summary>
    public const string Overflow = """
        (() => {
          const root = document.documentElement, main = document.querySelector('.enl-main');
          const wide = root.scrollWidth > root.clientWidth + 1 || main && main.scrollWidth > main.clientWidth + 1;
          let note = document.getElementById('enlight-overflow');
          if (wide && !note) {
            note = document.createElement('div'); note.id = 'enlight-overflow';
            note.textContent = 'Wider than this screen';
            note.style.cssText = 'position:fixed;top:0;left:0;right:0;z-index:9;background:#8a1f11;color:#fff;font:14px sans-serif;padding:4px 8px';
            document.body.append(note);
          } else if (!wide && note) note.remove();
        })();
        """ + Pick;

    public const string Normal = "window.enlightReview?.();" + Pick;

    /// <summary>Sets the look of the preview. It reaches the player without loading it again.</summary>
    public static string Theme(CourseContent course, CourseTheme theme)
    {
        return $"window.enlightPreview.theme({PlayerTheme.Json(course, theme)})";
    }

    /// <param name="modules">The other modules this device may run for the course. The rest are noted in place.</param>
    /// <param name="moduleFiles">Names the files of <paramref name="modules"/> that the preview serves.</param>
    public static string Show(
        CourseContent course, Guid page, IReadOnlyList<LearnerModule>? modules = null, string moduleFiles = "")
    {
        try
        {
            var learner = JsonSerializer.Serialize(
                LearnerProjection.Create(course, modules, placeholders: true), LearnerJson.Default.LearnerCourse);
            return $$"""window.enlightPreview.show({"course":{{learner}},"pageId":"{{page}}","player":"{{Player}}","modules":"{{moduleFiles}}"})""";
        }
        catch (Exception error) when (error is InvalidDataException or JsonException)
        {
            return $"window.enlightPreview.fail(\"{JsonEncodedText.Encode($"Not previewed: {error.Message}")}\")";
        }
    }
}
