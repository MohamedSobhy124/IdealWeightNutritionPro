import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed, discardPeriodicTasks, fakeAsync, tick } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { environment } from '../../../environments/environment';
import { AdminChatService } from '../../core/services/admin-chat.service';
import { StaffChatAlertComponent } from './staff-chat-alert.component';

describe('StaffChatAlertComponent', () => {
  const url = `${environment.apiBaseUrl}/admin/chats/unread`;

  function create(inShop: boolean) {
    TestBed.configureTestingModule({ providers: [provideRouter([]), provideHttpClient(), provideHttpClientTesting()] });
    const fixture = TestBed.createComponent(StaffChatAlertComponent);
    fixture.componentRef.setInput('inShop', inShop);
    fixture.detectChanges();
    return { fixture, http: TestBed.inject(HttpTestingController) };
  }

  it('in the shop it keeps asking for the count, without putting staff online, until it is gone', fakeAsync(() => {
    spyOnProperty(document, 'hidden').and.returnValue(false);
    const { fixture, http } = create(true);
    const start = spyOn(TestBed.inject(AdminChatService), 'start');
    http.expectOne(url).flush({ count: 0 });
    tick(10_000);
    http.expectOne(url).flush({ count: 2 });
    fixture.detectChanges();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('2');
    expect(start).not.toHaveBeenCalled();

    fixture.destroy();
    tick(30_000);
    http.expectNone(url);
    discardPeriodicTasks();
  }));

  it('in the admin area it leaves the asking to the admin area', () => {
    create(false).http.expectNone(url);
  });
});
