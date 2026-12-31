import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed, discardPeriodicTasks, fakeAsync, tick } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { AdminChatService } from '../../core/services/admin-chat.service';
import { StaffChatAlertComponent } from './staff-chat-alert.component';

describe('StaffChatAlertComponent', () => {
  const url = `${environment.apiBaseUrl}/admin/chats?filter=unread&page=1`;
  /** Unread chats, newest first: the minute of the last message of each. */
  const chats = (...minutes: number[]) => ({
    items: minutes.map((minute) => ({ lastMessageAt: new Date(2026, 11, 31, 10, minute).toISOString(), lastFromStaff: false })),
    totalCount: minutes.length,
  });

  function create(inShop: boolean) {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const fixture = TestBed.createComponent(StaffChatAlertComponent);
    fixture.componentRef.setInput('inShop', inShop);
    fixture.detectChanges();
    return { fixture, http: TestBed.inject(HttpTestingController) };
  }

  it('in the shop it shows the count and sounds for each new message, without putting staff online', fakeAsync(() => {
    spyOnProperty(document, 'hidden').and.returnValue(false);
    const { fixture, http } = create(true);
    const service = TestBed.inject(AdminChatService);
    const start = spyOn(service, 'start');
    const ring = spyOn(service as unknown as { ring(): void }, 'ring');
    const next = (...minutes: number[]) => {
      http.expectOne(url).flush(chats(...minutes));
      tick(10_000);
      return ring.calls.count();
    };
    expect(next(5)).withContext('already waiting').toBe(0);
    expect(next(5)).withContext('nothing new').toBe(0);
    expect(next(7)).withContext('second message in the same chat').toBe(1);
    expect(next(8, 7)).withContext('another customer').toBe(2);
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('2');
    expect(next(7)).withContext('one was read').toBe(2);
    expect(next()).withContext('all were read').toBe(2);
    expect(next(9)).withContext('new after none').toBe(3);
    expect(start).not.toHaveBeenCalled();

    http.expectOne(url).flush(chats());
    fixture.destroy();
    tick(30_000);
    http.expectNone(url);
    discardPeriodicTasks();
  }));

  it('in the admin area it leaves the asking to the admin area', () => {
    create(false).http.expectNone(url);
  });
});
