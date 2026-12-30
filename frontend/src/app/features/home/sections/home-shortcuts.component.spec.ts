import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { HomeShortcutsComponent } from './home-shortcuts.component';

describe('HomeShortcutsComponent', () => {
  it('links a department to its products and shows an icon when there is no photo', () => {
    TestBed.configureTestingModule({ imports: [HomeShortcutsComponent], providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(HomeShortcutsComponent);
    fixture.componentRef.setInput('items', [
      { id: 'c2', label: 'Sports', icon: 'fitness_center', image: 'data:image/gif;base64,R0lGODlhAQABAAAAACw=', link: ['/shop'], params: { categoryId: '2' } },
      { id: 'combos', label: 'Combos', icon: 'redeem', link: ['/combos'] },
    ]);
    fixture.detectChanges();
    const items = Array.from((fixture.nativeElement as HTMLElement).querySelectorAll('.sc__item'));
    expect(items.map((a) => a.getAttribute('href'))).toEqual(['/shop?categoryId=2', '/combos']);
    expect(items.map((a) => !!a.querySelector('img'))).toEqual([true, false]);
    expect(items[1].querySelector('.material-icons')!.textContent).toContain('redeem');
  });
});
