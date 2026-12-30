import { TestBed } from '@angular/core/testing';
import { HomeWhyComponent } from './home-why.component';

describe('HomeWhyComponent', () => {
  it('shows the title and every reason with its text', () => {
    TestBed.configureTestingModule({ imports: [HomeWhyComponent] });
    const fixture = TestBed.createComponent(HomeWhyComponent);
    fixture.componentRef.setInput('heading', 'Why us');
    fixture.componentRef.setInput('points', [
      { icon: 'verified', title: 'Original', lead: 'From official distributors' },
      { icon: 'sell', title: 'Fair prices', lead: 'Across the UAE' },
    ]);
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;
    expect(host.querySelector('h2')!.textContent).toContain('Why us');
    expect(Array.from(host.querySelectorAll('.wy__text')).map((x) => x.textContent!.trim())).toEqual(['OriginalFrom official distributors', 'Fair pricesAcross the UAE']);
  });
});
