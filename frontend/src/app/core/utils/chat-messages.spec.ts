import { ChatMessage } from '../models/chat.models';
import { mergeMessages, mergeNewest, newChatKey } from './chat-messages';

const message = (id: number): ChatMessage => ({ id, fromStaff: false, text: `${id}`, clientId: `c${id}`, sentAt: '2026-12-30T10:00:00Z' });
const ids = (messages: ChatMessage[]) => messages.map((m) => m.id);

describe('chat messages', () => {
  it('shows each message once and in order', () => {
    expect(ids(mergeMessages([message(1), message(3)], [message(3), message(2)]))).toEqual([1, 2, 3]);
  });

  it('keeps older messages that were loaded', () => {
    const merged = mergeNewest([message(1), message(2), message(3)], false, [message(3), message(4)], true);
    expect(ids(merged.messages)).toEqual([1, 2, 3, 4]);
    expect(merged.hasOlder).toBeFalse();
  });

  it('starts again from the newest when there would be a gap', () => {
    const merged = mergeNewest([message(1), message(2)], false, [message(8), message(9)], true);
    expect(ids(merged.messages)).toEqual([8, 9]);
    expect(merged.hasOlder).toBeTrue();
  });

  it('makes keys the API accepts', () => {
    for (let i = 0; i < 50; i++) expect(newChatKey()).toMatch(/^[\w-]{43}$/);
    expect(newChatKey()).not.toBe(newChatKey());
  });
});
