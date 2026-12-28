import { TestBed } from '@angular/core/testing';
import { LocaleService } from '../../../core/services/locale.service';
import { RichTextEditorComponent } from './rich-text-editor.component';

describe('RichTextEditorComponent', () => {
  const settle = () => new Promise((resolve) => setTimeout(resolve, 50));

  async function open(html: string) {
    const fixture = TestBed.createComponent(RichTextEditorComponent);
    const changes: string[] = [];
    fixture.componentInstance.registerOnChange((value) => changes.push(value));
    fixture.componentInstance.writeValue(html);
    fixture.detectChanges();
    await settle();
    const editor = fixture.nativeElement.querySelector('.ql-editor') as HTMLElement;
    /** Types at the end of the first line, and returns what would be saved. */
    const type = async (text: string) => {
      editor.querySelector('p, h2, li')!.append(text);
      await settle();
      return changes.at(-1);
    };
    return { fixture, editor, changes, type };
  }

  it('reports what staff type, not the text it was loaded with', async () => {
    const { fixture, editor, changes, type } = await open('<h2>First</h2>\n<ul>\n<li>one</li>\n</ul>');
    fixture.componentInstance.writeValue('<p>Second post</p>');
    await settle();
    expect(changes).toEqual([]);
    expect(editor.textContent).toBe('Second post');
    expect(await type(' edited')).toBe('<p>Second post edited</p>');
  });

  it('names its buttons and draws its words in the language of the page, also after a switch', async () => {
    const locale = TestBed.inject(LocaleService);
    locale.setLocale('ar');
    const { fixture } = await open('<p>Post</p>');
    const host = fixture.nativeElement as HTMLElement;
    document.body.append(host);
    const names = () => [...host.querySelectorAll('.ql-toolbar button')].map((b) => b.getAttribute('aria-label'));
    const drawn = () => getComputedStyle(host.querySelector('.ql-picker-label')!, '::before').content;
    expect(names()).toEqual(['غامق', 'مائل', 'تسطير', 'يتوسطه خط', 'قائمة مرقمة', 'قائمة نقطية', 'رابط', 'مسح التنسيق']);
    expect(drawn()).toBe('"نص عادي"');

    locale.setLocale('en');
    fixture.detectChanges();
    expect(names().slice(0, 2)).toEqual(['Bold', 'Italic']);
    expect(drawn()).toBe('"Normal"');
    host.remove();
  });

  it('keeps everything else in a post when one line is edited', async () => {
    const rest =
      '<h3>Why it works</h3><ul><li>One <strong>bold</strong> point</li><li>Two<ul><li>Inside</li></ul></li></ul>' +
      '<ol><li>First</li><li>Second</li></ol><p><br></p>' +
      '<p>See <a href="/blog/sleep?culture=ar">النوم</a> &amp; <em>rest</em>.</p>';
    const { type } = await open('<p>Intro</p>' + rest);
    expect(await type('!')).toBe('<p>Intro!</p>' + rest);
  });

  it('saves bullets as bullets, also when an older save stored them as a numbered list', async () => {
    const { type } = await open(
      '<ol><li data-list="bullet"><span class="ql-ui" contenteditable="false"></span>Point</li></ol>',
    );
    expect(await type('s')).toBe('<ul><li>Points</li></ul>');
  });

  it('makes a bullet list from the toolbar, and reports an emptied text as empty', async () => {
    const { fixture, editor, changes } = await open('<p>Point</p>');
    const host = fixture.nativeElement as HTMLElement;
    const range = document.createRange();
    document.body.append(host);
    editor.focus();
    range.selectNodeContents(editor.querySelector('p')!);
    getSelection()!.removeAllRanges();
    getSelection()!.addRange(range);
    await settle();
    host.querySelector<HTMLButtonElement>('button.ql-list[value="bullet"]')!.click();
    await settle();
    expect(changes.at(-1)).toBe('<ul><li>Point</li></ul>');

    editor.innerHTML = '';
    await settle();
    expect(changes.at(-1)).toBe('');
  });
});
