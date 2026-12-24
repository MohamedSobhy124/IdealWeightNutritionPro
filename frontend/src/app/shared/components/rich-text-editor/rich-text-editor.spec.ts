import { TestBed } from '@angular/core/testing';
import { RichTextEditorComponent } from './rich-text-editor.component';

describe('RichTextEditorComponent', () => {
  const settle = () => new Promise((resolve) => setTimeout(resolve, 50));

  it('reports what staff type, not the text it was loaded with', async () => {
    const fixture = TestBed.createComponent(RichTextEditorComponent);
    const changes: string[] = [];
    fixture.componentInstance.registerOnChange((value) => changes.push(value));
    // Quill rewrites this HTML, which used to look like an edit.
    fixture.componentInstance.writeValue('<h2>First</h2><p>A <b>post</b></p><ul><li>one</li></ul>');
    fixture.detectChanges();
    await settle();
    fixture.componentInstance.writeValue('<p>Second <b>post</b></p><ul><li>two</li></ul>');
    await settle();
    expect(changes).toEqual([]);

    const editor = fixture.nativeElement.querySelector('.ql-editor') as HTMLElement;
    expect(editor.textContent).toContain('Second post');
    editor.querySelector('p')!.append(' edited');
    await settle();
    expect(changes.at(-1)).toContain('</strong> edited');
    fixture.destroy();
  });
});
