import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { ContactFloatingComponent } from './contact-floating.component';

describe('ContactFloatingComponent', () => {
  it('opens the phone app with the store number', () => {
    TestBed.configureTestingModule({
      imports: [ContactFloatingComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    const fixture = TestBed.createComponent(ContactFloatingComponent);
    fixture.detectChanges();
    TestBed.inject(HttpTestingController)
      .expectOne(`${environment.apiBaseUrl}/content/call`)
      .flush({ enabled: true, phoneNumber: '+971 50 000 0000' });
    fixture.detectChanges();

    const link = fixture.nativeElement.querySelector('.floating-call-btn') as HTMLAnchorElement;
    expect(link.getAttribute('href')).toBe('tel:+971500000000');
  });

  it('hides while scrolling down, and comes back on the way up and at the top', () => {
    TestBed.configureTestingModule({
      imports: [ContactFloatingComponent],
      providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()],
    });
    const fixture = TestBed.createComponent(ContactFloatingComponent);
    fixture.detectChanges();
    const hiddenAfter = (y: number) => {
      fixture.componentInstance.scrolledTo(y);
      fixture.detectChanges();
      return (fixture.nativeElement as HTMLElement).classList.contains('scrolled-away');
    };
    expect(hiddenAfter(60)).withContext('still at the top').toBeFalse();
    expect(hiddenAfter(400)).withContext('down').toBeTrue();
    expect(hiddenAfter(396)).withContext('a resting finger').toBeTrue();
    expect(hiddenAfter(300)).withContext('up').toBeFalse();
    expect(hiddenAfter(303)).withContext('a resting finger').toBeFalse();
    expect(hiddenAfter(500)).withContext('down again').toBeTrue();
    expect(hiddenAfter(0)).withContext('at the top').toBeFalse();
  });
});
