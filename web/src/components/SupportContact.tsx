import { useEffect, useRef, useState, type FormEvent } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { useQuery, useQueryClient } from '@tanstack/react-query';
import { Headset, Mail, MessageCircle, Phone } from 'lucide-react';
import { contentApi } from '../api/content';
import { ApiError } from '../api/http';
import { supportApi } from '../api/support';
import { useAuth } from '../context/AuthContext';
import { formatDateTime } from '../lib/datetime';
import { useRealtimeEvent } from '../lib/realtime';
import QueryState from './QueryState';
import './SupportContact.css';

/** The conversation with customer service, opened from "Chat với CSKH" (signed-in buyers only). */
const SupportChatPanel = () => {
  const queryClient = useQueryClient();
  const chat = useQuery({ queryKey: ['support-chat'], queryFn: supportApi.mine, refetchInterval: 30_000 });
  const [body, setBody] = useState('');
  const [sending, setSending] = useState(false);
  const [error, setError] = useState('');
  const end = useRef<HTMLDivElement>(null);
  useRealtimeEvent('support.message', () => void queryClient.invalidateQueries({ queryKey: ['support-chat'] }));
  const unread = chat.data?.unread ?? 0;
  const count = chat.data?.messages.length ?? 0;
  useEffect(() => {
    if (unread > 0) void supportApi.read().catch(() => undefined);
  }, [unread]);
  useEffect(() => {
    end.current?.scrollIntoView?.({ block: 'end' });
  }, [count]);

  const send = async (e: FormEvent<HTMLFormElement>) => {
    e.preventDefault();
    if (!body.trim() || sending) return;
    setSending(true);
    setError('');
    try {
      await supportApi.send(body.trim());
      setBody('');
      void queryClient.invalidateQueries({ queryKey: ['support-chat'] });
    } catch (err) {
      setError(err instanceof ApiError ? err.message : 'Không gửi được tin nhắn.');
    } finally {
      setSending(false);
    }
  };

  return (
    <div className="support-chat" data-testid="support-chat">
      <QueryState query={chat}>
        {(d) => (
          <div className="support-chat-messages" aria-live="polite">
            {d.messages.length === 0 && <p className="support-chat-hint">Hãy để lại câu hỏi, nhân viên CSKH sẽ trả lời bạn sớm nhất.</p>}
            {d.messages.map((m) => (
              <div key={m.id} className={`support-msg ${m.fromStaff ? 'staff' : 'me'}`} data-testid="support-message">
                {m.fromStaff && <span className="support-msg-name">{m.senderName ?? 'CSKH'}</span>}
                <p>{m.body}</p>
                <span className="support-msg-time">{formatDateTime(m.createdAt)}</span>
              </div>
            ))}
            <div ref={end} />
          </div>
        )}
      </QueryState>
      <form className="support-chat-form" onSubmit={send}>
        <input value={body} onChange={(e) => setBody(e.target.value)} maxLength={2000} placeholder="Nhập tin nhắn…" aria-label="Tin nhắn cho CSKH" />
        <button type="submit" disabled={!body.trim() || sending} data-testid="support-send">Gửi</button>
      </form>
      {error && <div className="support-chat-error" role="alert">{error}</div>}
    </div>
  );
};

/** UC55: hotline (tap to call), email and "Chat với CSKH" on the help center. */
const SupportContact = () => {
  const { isLoggedIn } = useAuth();
  const location = useLocation();
  const site = useQuery({ queryKey: ['site'], queryFn: contentApi.site, staleTime: 3_600_000 });
  const [open, setOpen] = useState(false);
  const hotline = site.data?.hotline;
  return (
    <section className="support-contact" aria-labelledby="support-contact-title" data-testid="support-contact">
      <h2 id="support-contact-title"><Headset size={20} aria-hidden /> Bạn cần thêm hỗ trợ?</h2>
      <div className="support-contact-actions">
        {hotline && (
          <a className="support-contact-btn" href={`tel:${hotline.replace(/\s+/g, '')}`} data-testid="support-hotline">
            <Phone size={16} aria-hidden /> Gọi hotline {hotline}
          </a>
        )}
        {site.data?.supportEmail && (
          <a className="support-contact-btn" href={`mailto:${site.data.supportEmail}`}><Mail size={16} aria-hidden /> {site.data.supportEmail}</a>
        )}
        {isLoggedIn ? (
          <button type="button" className="support-contact-btn primary" onClick={() => setOpen((o) => !o)} aria-expanded={open} data-testid="support-open">
            <MessageCircle size={16} aria-hidden /> Chat với CSKH
          </button>
        ) : (
          <Link className="support-contact-btn primary" to="/dang-nhap" state={{ from: location.pathname }}>
            <MessageCircle size={16} aria-hidden /> Đăng nhập để chat với CSKH
          </Link>
        )}
      </div>
      {open && isLoggedIn && <SupportChatPanel />}
    </section>
  );
};

export default SupportContact;
