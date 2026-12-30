import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { Category } from '../../../core/models/catalogue.models';
import { resolveShopGoals } from '../../../core/utils/shop-goals';
import { HomeFinderComponent } from './home-finder.component';

describe('HomeFinderComponent', () => {
  it('opens the finder with the chosen goal, and the whole finder from the main button', () => {
    TestBed.configureTestingModule({ imports: [HomeFinderComponent], providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(HomeFinderComponent);
    fixture.componentRef.setInput('goals', resolveShopGoals([{ id: 1, name: 'Sports Nutrition' }, { id: 2, name: 'Weight Management' }] as Category[]));
    fixture.detectChanges();
    const host = fixture.nativeElement as HTMLElement;
    expect(Array.from(host.querySelectorAll('.hf__goal')).map((a) => a.getAttribute('href'))).toEqual(['/finder?goal=strength', '/finder?goal=weight']);
    expect(host.querySelector('.hf__cta')!.getAttribute('href')).toBe('/finder');
    expect(host.querySelectorAll('.hf__steps li').length).toBe(3);
  });
});
