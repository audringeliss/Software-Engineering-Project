import { useEffect, useState } from 'react';

const TICK_MS = 250;

export default function TurnStatusBar({
    deadlineAt,
    clockOffsetMs = 0,
    totalSeconds = 60,
    headline,
    detail,
    tone = 'others',
}) {
    const [now, setNow] = useState(() => Date.now());

    useEffect(() => {
        if (!deadlineAt) return undefined;
        const timer = window.setInterval(() => setNow(Date.now()), TICK_MS);
        return () => window.clearInterval(timer);
    }, [deadlineAt]);

    const deadline = deadlineAt ? Date.parse(deadlineAt) : Number.NaN;
    const hasDeadline = Number.isFinite(deadline);
    const remainingMs = hasDeadline
        ? Math.min(totalSeconds * 1000, Math.max(0, deadline - (now + clockOffsetMs)))
        : null;
    const secondsRemaining = remainingMs === null ? null : Math.ceil(remainingMs / 1000);
    const progress = remainingMs === null ? 1 : remainingMs / (totalSeconds * 1000);
    const isUrgent = secondsRemaining !== null && secondsRemaining <= 10;
    const isExpired = secondsRemaining === 0;

    const timeLabel = secondsRemaining === null
        ? '--:--'
        : `${String(Math.floor(secondsRemaining / 60)).padStart(2, '0')}:${String(secondsRemaining % 60).padStart(2, '0')}`;

    return (
        <section
            className={[
                'turn-status',
                `turn-status--${tone}`,
                isUrgent ? 'turn-status--urgent' : '',
            ].filter(Boolean).join(' ')}
            aria-label="Turn status"
        >
            <div className="turn-status__main">
                <span className="turn-status__pulse" aria-hidden="true" />
                <div className="turn-status__text" aria-live="polite">
                    <strong className="turn-status__headline">{headline}</strong>
                    {detail && <span className="turn-status__detail">{detail}</span>}
                </div>
                <div
                    className="turn-status__clock"
                    role="timer"
                    aria-label={`Time left: ${timeLabel}`}
                >
                    <span className="turn-status__clock-label">
                        {isExpired ? 'Time up' : 'Time left'}
                    </span>
                    <strong>{isExpired ? 'Switching…' : timeLabel}</strong>
                </div>
            </div>
            <div className="turn-status__track" aria-hidden="true">
                <span
                    className="turn-status__fill"
                    style={{ transform: `scaleX(${progress})` }}
                />
            </div>
        </section>
    );
}
