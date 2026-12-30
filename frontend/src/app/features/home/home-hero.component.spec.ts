import { ComponentFixture, TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { HomeHeroComponent } from './home-hero.component';

describe('HomeHeroComponent video', () => {
  const connection = Object.getOwnPropertyDescriptor(navigator, 'connection');

  function show(network: object | undefined, promos: object[] = []) {
    Object.defineProperty(navigator, 'connection', { configurable: true, value: network });
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(HomeHeroComponent);
    fixture.componentRef.setInput('media', { video: '/videos/x.mp4', image: '/images/poster.jpg' });
    fixture.componentRef.setInput('promos', promos);
    fixture.detectChanges();
    return fixture.componentInstance as unknown as { showVideo(): boolean; videoTime(): boolean; goTo(i: number): void };
  }

  afterEach(() => {
    delete (navigator as { connection?: unknown }).connection;
    if (connection) Object.defineProperty(navigator, 'connection', connection);
  });

  it('is left out with data saver or a slow connection', () => {
    expect(show({ saveData: true, effectiveType: '4g' }).showVideo()).toBeFalse();
    TestBed.resetTestingModule();
    expect(show({ saveData: false, effectiveType: '3g' }).showVideo()).toBeFalse();
    TestBed.resetTestingModule();
    expect(show(undefined).showVideo()).toBe(!matchMedia('(prefers-reduced-motion: reduce)').matches);
  });

  it('stops sliding by itself once the shopper picks a banner', () => {
    const hero = show(undefined, [{ kind: 'flash', title: 'Sale', link: ['/'], image: null }]) as unknown as { autoplaying(): boolean; browse(d: number): void };
    hero.browse(1);
    expect(hero.autoplaying()).toBeFalse();
  });

  describe('pause button', () => {
    const promo = { kind: 'flash', title: 'Sale', link: ['/'], image: null };
    const icon = (fixture: ComponentFixture<unknown>) => {
      fixture.detectChanges();
      return (fixture.nativeElement as HTMLElement).querySelector('.bn__pause')?.textContent?.trim() ?? null;
    };
    function open(touch: boolean, video: string | null) {
      spyOn(window, 'matchMedia').and.callFake((query: string) => ({ matches: touch && query.includes('hover: none') }) as MediaQueryList);
      TestBed.configureTestingModule({ providers: [provideRouter([])] });
      const fixture = TestBed.createComponent(HomeHeroComponent);
      fixture.componentRef.setInput('media', { video, image: '/images/poster.jpg' });
      fixture.componentRef.setInput('promos', [promo]);
      fixture.detectChanges();
      return { fixture, hero: fixture.componentInstance as unknown as { goTo(i: number): void; tookOver(): boolean; userPaused(): boolean } };
    }
    const press = (fixture: ComponentFixture<unknown>) =>
      ((fixture.nativeElement as HTMLElement).querySelector('.bn__pause') as HTMLButtonElement).click();

    it('starts the slides again after the shopper picked one', () => {
      const { fixture, hero } = open(false, null);
      expect(icon(fixture)).toBe('pause');
      hero.goTo(1);
      expect(icon(fixture)).toBe('play_arrow');
      press(fixture);
      expect(icon(fixture)).toBe('pause');
      expect(hero.tookOver()).toBeFalse();
      press(fixture);
      expect(icon(fixture)).toBe('play_arrow');
      expect(hero.userPaused()).toBeTrue();
    });

    it('only shows on a phone while the video does', () => {
      const { fixture, hero } = open(true, '/videos/x.mp4');
      expect(icon(fixture)).toBeNull();
      hero.goTo(1);
      expect(icon(fixture)).toBe('pause');
      press(fixture);
      expect(icon(fixture)).toBe('play_arrow');
    });
  });

  it('waits until its banner is the one showing', () => {
    const hero = show(undefined, [{ kind: 'flash', title: 'Sale', link: ['/'], image: null }]);
    expect(hero.videoTime()).toBeFalse();
    hero.goTo(1);
    expect(hero.videoTime()).toBeTrue();
  });
});
