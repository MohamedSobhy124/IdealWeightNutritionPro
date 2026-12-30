import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { LocaleService } from '../../../core/services/locale.service';
import { STORE_BRANCHES } from '../../../core/utils/store-branches';
import { HomeDiscoverComponent } from './home-discover.component';

describe('HomeDiscoverComponent', () => {
  it('counts two branches in proper Arabic and links each one to its map', () => {
    TestBed.configureTestingModule({ imports: [HomeDiscoverComponent], providers: [provideRouter([])] });
    spyOn(TestBed.inject(LocaleService), 'pick').and.callFake((_en: string, ar?: string | null) => ar ?? '');
    const fixture = TestBed.createComponent(HomeDiscoverComponent);
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;
    expect(host.querySelector('.vs__chip')!.textContent).toContain('فرعان في أبوظبي');
    expect(Array.from(host.querySelectorAll('.vs__dir')).map((a) => a.getAttribute('href'))).toEqual(STORE_BRANCHES.map((b) => b.mapUrl));
    expect(host.querySelector('.vs__call')!.getAttribute('href')).toContain('tel:');
  });
});
