import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { HomeSpotlightComponent } from './home-spotlight.component';

describe('HomeSpotlightComponent', () => {
  function show(inputs: Record<string, unknown>) {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(HomeSpotlightComponent);
    for (const [name, value] of Object.entries(inputs)) fixture.componentRef.setInput(name, value);
    fixture.detectChanges();
    return fixture;
  }

  it('shows the real discount and asks the page to add the product', () => {
    const fixture = show({ deal: { title: 'Whey', slug: 'whey', image: '/x.webp', price: 100, listPrice: 125 }, addLabel: 'Add' });
    const host = fixture.nativeElement as HTMLElement;
    let added = 0;
    fixture.componentInstance.add.subscribe(() => added++);
    expect(host.querySelector('.sp__off')!.textContent).toBe('-20%');
    expect(host.querySelector('.sp__save')!.textContent).toMatch(/25[.,٫]00|٢٥/);
    host.querySelector<HTMLButtonElement>('.sp__cta')!.click();
    expect(added).toBe(1);
  });

  it('links each price tile to the shop filter and hides when there is nothing to show', () => {
    const host = show({ tiles: [{ label: 'Under 50', params: { maxPrice: '50' }, image: '/x.webp' }] }).nativeElement as HTMLElement;
    expect(host.querySelector('.sp__tile')!.getAttribute('href')).toBe('/shop?maxPrice=50');
    expect(host.querySelector('.sp__deal')).toBeNull();
    TestBed.resetTestingModule();
    expect((show({}).nativeElement as HTMLElement).querySelector('.sp')).toBeNull();
  });
});
