import { Component, useCallback, useEffect, useRef, useState } from 'react';
import './App.css';
import Auth from './components/Auth';
import CardGrid from './components/CardGrid';
import CategorySelector from './components/CategorySelector';
import SecretCardSelector from './components/SecretCardSelector';
import QnaHistory from './components/QnaHistory';
import QuestionPanel from './components/QuestionPanel';
import RoomLobby from './components/RoomLobby';
import RoomSetup from './components/RoomSetup';
import GuessModal from './components/GuessModal';
import RoomChat from './components/RoomChat';
import StatisticsPanel from './components/StatisticsPanel';
import TurnStatusBar from './components/TurnStatusBar';
import { authFetch, getAuthSession, logoutUser } from './services/authService';

const ROOM_SESSION_KEY = 'guesswhoRoomSession';
const POPUP_DURATION_MS = 8000;
const WRONG_GUESS_POPUP_MS = 5000;
const BYSTANDER_POPUP_MS = 6000;
const MAX_TURN_SECONDS = 60;

const PHASE_ORDER = {
    WaitingForPlayer: 0,
    WaitingForCategory: 1,
    CategoryProposed: 2,
    SelectingTarget: 3,
    Playing: 4,
    GameOver: 5,
};

function getPhaseRank(status) {
    return Object.prototype.hasOwnProperty.call(PHASE_ORDER, status) ? PHASE_ORDER[status] : -1;
}

function normalizeTeamKey(raw) {
    const val = String(raw ?? '').trim().toLowerCase();
    if (val === 'teama' || val === 'team a' || val === 'a') return 'teamA';
    if (val === 'teamb' || val === 'team b' || val === 'b') return 'teamB';
    return '';
}

function getTeamDisplayName(teamKey) {
    const normalized = normalizeTeamKey(teamKey);
    if (normalized === 'teamA') return 'Team A';
    if (normalized === 'teamB') return 'Team B';
    return '';
}

function formatScore(value) {
    const num = Number(value);
    if (!Number.isFinite(num)) return '0';
    return Number.isInteger(num) ? String(num) : num.toFixed(1);
}

class ErrorBoundary extends Component {
    constructor(props) {
        super(props);
        this.state = { error: null };
    }

    static getDerivedStateFromError(error) {
        return { error };
    }

    componentDidCatch(error, info) {
        console.error('UI ErrorBoundary caught error:', error, info);
    }

    render() {
        if (this.state.error) {
            return (
                <div className="game-app">
                    <section className="panel error-boundary-panel">
                        <h2>Render Error</h2>
                        <p className="game-error error-boundary-message">
                            {this.state.error?.message || 'An unexpected error occurred while rendering.'}
                        </p>
                        <button
                            type="button"
                            className="primary-button"
                            onClick={() => {
                                this.setState({ error: null });
                                window.location.reload();
                            }}
                        >
                            Reload App
                        </button>
                    </section>
                </div>
            );
        }
        return this.props.children;
    }
}

function normalizeCards(cards) {
    if (!Array.isArray(cards)) return [];
    return cards.map(card => ({
        ...card,
        id: String(card?.id ?? card?.Id ?? ''),
        isFlipped: Boolean(card?.isFlipped ?? card?.IsFlipped ?? false),
    }));
}

function getSavedRoomSession() {
    try {
        const raw = localStorage.getItem(ROOM_SESSION_KEY);
        return raw ? JSON.parse(raw) : null;
    } catch {
        localStorage.removeItem(ROOM_SESSION_KEY);
        return null;
    }
}

function GuessWhoContent() {
    const [currentUser, setCurrentUser] = useState(() => getAuthSession()?.username ?? null);
    const [roomSession, setRoomSession] = useState(getSavedRoomSession);
    const [roomState, setRoomState] = useState(null);
    const [isRoomActive, setIsRoomActive] = useState(false);
    const [isConfiguringRoom, setIsConfiguringRoom] = useState(false);
    const [configuredSettings, setConfiguredSettings] = useState({
        playersCount: 2,
        gameMode: 'EveryoneVsEveryone',
    });
    const [playerStats, setPlayerStats] = useState(null);
    const [statisticsError, setStatisticsError] = useState('');
    const [isLoadingStatistics, setIsLoadingStatistics] = useState(false);
    const [showStatistics, setShowStatistics] = useState(false);
    const [categories, setCategories] = useState([]);
    const [selectedCategory, setSelectedCategory] = useState('');
    const [cards, setCards] = useState([]);
    const [selectedTargetId, setSelectedTargetId] = useState(null);
    const [selectedQuestionTargetId, setSelectedQuestionTargetId] = useState('');
    const [selectedGuessTargetId, setSelectedGuessTargetId] = useState('');
    const [peekTargetPlayerId, setPeekTargetPlayerId] = useState('');
    const [winningCard, setWinningCard] = useState(null);
    const [questionInput, setQuestionInput] = useState('');
    const [gameError, setGameError] = useState('');
    const [wrongGuessPopup, setWrongGuessPopup] = useState(null);
    const [correctGuessPopup, setCorrectGuessPopup] = useState(null);
    const [bystanderQuestionPopup, setBystanderQuestionPopup] = useState(null);
    const [isSubmitting, setIsSubmitting] = useState(false);
    const [showGuessModal, setShowGuessModal] = useState(false);
    const [showOpponentDeckModal, setShowOpponentDeckModal] = useState(false);
    const [answerPopup, setAnswerPopup] = useState(null);
    const [dismissedPromptKey, setDismissedPromptKey] = useState('');
    const [copiedRoomCode, setCopiedRoomCode] = useState(false);
    const [mySolvedIds, setMySolvedIds] = useState([]);
    const [clockOffsetMs, setClockOffsetMs] = useState(0);
    const clockOffsetRef = useRef(null);
    const pendingFlipsRef = useRef(new Map());
    const roomStateVersion = useRef(0);
    const latestRoomStateRef = useRef(null);
    const lastRoundNumberRef = useRef(null);
    const prevMyHistoryCountRef = useRef(0);
    const lastSeenWrongGuessIdRef = useRef(null);
    const lastSeenBystanderKeyRef = useRef('');
    const prevMyScoreRef = useRef(0);
    const pendingWrongGuessCardRef = useRef(null);
    const pendingGuessTargetIdRef = useRef('');

    const resetForNewRound = (state) => {
        const roundNumber = state?.roundNumber;
        if (typeof roundNumber !== 'number') return false;

        const previousRound = lastRoundNumberRef.current;
        lastRoundNumberRef.current = roundNumber;
        if (previousRound === null || roundNumber <= previousRound) return false;

        setSelectedCategory('');
        setCards([]);
        setSelectedTargetId(null);
        setSelectedQuestionTargetId('');
        setSelectedGuessTargetId('');
        setPeekTargetPlayerId('');
        setWinningCard(null);
        setQuestionInput('');
        setShowGuessModal(false);
        setShowOpponentDeckModal(false);
        setAnswerPopup(null);
        setWrongGuessPopup(null);
        setCorrectGuessPopup(null);
        setBystanderQuestionPopup(null);
        setDismissedPromptKey('');
        setMySolvedIds([]);
        pendingFlipsRef.current.clear();
        prevMyHistoryCountRef.current = 0;
        lastSeenWrongGuessIdRef.current = null;
        lastSeenBystanderKeyRef.current = '';
        prevMyScoreRef.current = 0;
        pendingWrongGuessCardRef.current = null;
        pendingGuessTargetIdRef.current = '';
        return true;
    };

    const isStaleSnapshot = (incomingState) => {
        const current = latestRoomStateRef.current;
        if (!current || !incomingState) return false;

        const currentRound = typeof current.roundNumber === 'number' ? current.roundNumber : 1;
        const incomingRound = typeof incomingState.roundNumber === 'number' ? incomingState.roundNumber : currentRound;

        if (incomingRound < currentRound) return true;
        if (incomingRound > currentRound) return false;

        const currentRank = getPhaseRank(current.status);
        const incomingRank = getPhaseRank(incomingState.status);
        if (currentRank >= getPhaseRank('SelectingTarget') && incomingRank < currentRank) {
            return true;
        }

        if (current.hasSelectedTarget && !incomingState.hasSelectedTarget) {
            return true;
        }

        return false;
    };

    const commitRoomState = (state, bumpVersion = false) => {
        if (!state || typeof state !== 'object') return;
        const isNewRound = resetForNewRound(state);
        if (!isNewRound && isStaleSnapshot(state)) {
            return;
        }

        if (bumpVersion) {
            roomStateVersion.current += 1;
        }
        latestRoomStateRef.current = state;
        setRoomState(state);

        const serverTime = Date.parse(state.serverTime ?? state.ServerTime ?? '');
        if (Number.isFinite(serverTime)) {
            const sample = serverTime - Date.now();
            const previous = clockOffsetRef.current;
            const next = previous === null ? sample : previous * 0.7 + sample * 0.3;
            clockOffsetRef.current = next;
            setClockOffsetMs(Math.round(next));
        }

        if (state.status !== 'SelectingTarget' && !state.hasSelectedTarget) {
            setSelectedTargetId(null);
        } else if (state.hasSelectedTarget) {
            const confirmedId = state.myTargetCard?.id ?? state.myTargetCard?.Id ?? null;
            if (confirmedId !== null && confirmedId !== undefined) {
                setSelectedTargetId(String(confirmedId));
            }
        }

        if (state.category) {
            setSelectedCategory(state.category);
        }
        if (Array.isArray(state.board) && state.board.length > 0) {
            const pendingFlips = pendingFlipsRef.current;
            const serverCards = normalizeCards(state.board);
            setCards(pendingFlips.size === 0
                ? serverCards
                : serverCards.map(card => (
                    pendingFlips.has(card.id)
                        ? { ...card, isFlipped: pendingFlips.get(card.id).desired }
                        : card
                )));
        }
    };

    useEffect(() => {
        if (!currentUser) return;
        fetch('/api/cards/categories')
            .then(res => {
                if (!res.ok) throw new Error(`HTTP ${res.status}`);
                return res.json();
            })
            .then(data => {
                const list = Array.isArray(data) ? data : data?.categories;
                setCategories(Array.isArray(list) ? list : []);
            })
            .catch(() => setGameError('Could not load categories.'));
    }, [currentUser]);

    const savedRoomSession = roomSession?.playerName === currentUser ? roomSession : null;
    const activeRoomSession = isRoomActive ? savedRoomSession : null;
    const myPlayerId = roomState?.playerId || activeRoomSession?.playerId || '';
    const myRole = roomState?.role || activeRoomSession?.role;
    const gameMode =
        roomState?.gameMode
        ?? roomState?.GameMode
        ?? configuredSettings.gameMode
        ?? 'EveryoneVsEveryone';
    const normalizedMode = String(gameMode).toLowerCase();
    const isEveryoneVsEveryone = normalizedMode === 'everyonevseveryone';
    const isMysteryDetective = normalizedMode === 'mysterydetective';
    const isTeamMode = normalizedMode === 'teamguesswho';

    const players = Array.isArray(roomState?.players) ? roomState.players : [];
    const meSeat = players.find(
        p => String(p?.playerId ?? p?.PlayerId ?? '').toLowerCase() === String(myPlayerId).toLowerCase()
    );
    const myTeamKey = normalizeTeamKey(
        roomState?.myTeamKey
        ?? roomState?.MyTeamKey
        ?? meSeat?.teamKey
        ?? meSeat?.TeamKey
        ?? ''
    );
    const myTeamLabel = getTeamDisplayName(myTeamKey);

    const teammateSeat = isTeamMode && myTeamKey
        ? players.find(p => {
            const pid = String(p?.playerId ?? p?.PlayerId ?? '').toLowerCase();
            if (pid === String(myPlayerId).toLowerCase()) return false;
            return normalizeTeamKey(p?.teamKey ?? p?.TeamKey) === myTeamKey;
        })
        : null;
    const teammateName = teammateSeat?.name ?? teammateSeat?.Name ?? roomState?.teammateName ?? roomState?.TeammateName ?? '';
    const teammateTargetCard =
        roomState?.teammateTargetCard
        ?? roomState?.TeammateTargetCard
        ?? teammateSeat?.targetCard
        ?? teammateSeat?.TargetCard
        ?? null;

    const opponents = players.filter(p => {
        const pid = String(p?.playerId ?? p?.PlayerId ?? '').toLowerCase();
        if (pid === String(myPlayerId).toLowerCase()) return false;
        if (isTeamMode && myTeamKey) {
            const pTeam = normalizeTeamKey(p?.teamKey ?? p?.TeamKey);
            if (pTeam && pTeam === myTeamKey) return false;
        }
        return true;
    });
    const opponentsLabel = opponents.map(o => o?.name || o?.Name).filter(Boolean).join(', ');

    const isQuestionAskedByMe = useCallback((q) => {
        const askerId = String(q?.askedByPlayerId ?? q?.AskedByPlayerId ?? '');
        if (askerId && myPlayerId) {
            return askerId.toLowerCase() === String(myPlayerId).toLowerCase();
        }
        return (q?.askedByRole || q?.AskedByRole || q?.playerId || q?.PlayerId) === myRole;
    }, [myPlayerId, myRole]);

    const isQuestionVisibleInHistory = useCallback((q) => {
        if (!isTeamMode || !myTeamKey) return true;
        const askerId = String(q?.askedByPlayerId ?? q?.AskedByPlayerId ?? '').toLowerCase();
        const askerRole = String(q?.askedByRole ?? q?.AskedByRole ?? '');
        const askerSeat = players.find(p =>
            (askerId && String(p?.playerId ?? p?.PlayerId ?? '').toLowerCase() === askerId) ||
            (askerRole && (p?.role ?? p?.Role) === askerRole)
        );
        const askerTeam = normalizeTeamKey(
            q?.askedByTeamKey
            ?? q?.AskedByTeamKey
            ?? askerSeat?.teamKey
            ?? askerSeat?.TeamKey
            ?? ''
        );
        if (!askerTeam) return true;
        return askerTeam === myTeamKey;
    }, [isTeamMode, myTeamKey, players]);

    const closeStatistics = useCallback(() => setShowStatistics(false), []);

    const serverMyGuessedIds =
        roomState?.myGuessedTargetPlayerIds
        ?? roomState?.MyGuessedTargetPlayerIds
        ?? meSeat?.guessedTargetPlayerIds
        ?? meSeat?.GuessedTargetPlayerIds
        ?? [];

    const teamSharedGuessedIds = isTeamMode && myTeamKey
        ? players
            .filter(p => normalizeTeamKey(p?.teamKey ?? p?.TeamKey) === myTeamKey)
            .flatMap(p => p?.guessedTargetPlayerIds ?? p?.GuessedTargetPlayerIds ?? [])
        : [];

    const normalizedMyGuessedIds = new Set([
        ...(Array.isArray(serverMyGuessedIds) ? serverMyGuessedIds : []).map(id => String(id).toLowerCase()),
        ...(Array.isArray(teamSharedGuessedIds) ? teamSharedGuessedIds : []).map(id => String(id).toLowerCase()),
        ...mySolvedIds.map(id => String(id).toLowerCase()),
    ]);

    const isOpponentGuessedByMe = useCallback(
        (opponent) => {
            const oid = String(opponent?.playerId ?? opponent?.PlayerId ?? '').toLowerCase();
            return Boolean(oid) && normalizedMyGuessedIds.has(oid);
        },
        [normalizedMyGuessedIds]
    );

    useEffect(() => {
        const availableIds = opponents
            .map(o => String(o?.playerId ?? o?.PlayerId ?? ''))
            .filter(Boolean);
        if (availableIds.length === 0) return;

        const hasQuestionTarget = availableIds.some(
            id => id.toLowerCase() === String(selectedQuestionTargetId).toLowerCase()
        );
        if (!selectedQuestionTargetId || !hasQuestionTarget) {
            setSelectedQuestionTargetId(availableIds[0]);
        }

        const unguessed = opponents.find(o => !isOpponentGuessedByMe(o));
        const nextGuessId = String(unguessed?.playerId ?? unguessed?.PlayerId ?? availableIds[0]);
        const hasGuessTarget = availableIds.some(
            id => id.toLowerCase() === String(selectedGuessTargetId).toLowerCase()
        );
        if (
            !selectedGuessTargetId ||
            !hasGuessTarget ||
            normalizedMyGuessedIds.has(String(selectedGuessTargetId).toLowerCase())
        ) {
            setSelectedGuessTargetId(nextGuessId);
        }

        const hasPeekTarget = availableIds.some(
            id => id.toLowerCase() === String(peekTargetPlayerId).toLowerCase()
        );
        if (!peekTargetPlayerId || !hasPeekTarget) {
            setPeekTargetPlayerId(availableIds[0]);
        }
    }, [
        players,
        meSeat,
        opponents,
        myPlayerId,
        selectedQuestionTargetId,
        selectedGuessTargetId,
        peekTargetPlayerId,
        isOpponentGuessedByMe,
        normalizedMyGuessedIds,
    ]);

    useEffect(() => {
        if (!activeRoomSession?.roomCode || !activeRoomSession?.playerId) return;
        let isActive = true;
        let timeoutId;

        const refreshRoom = async () => {
            const requestedVersion = roomStateVersion.current;
            try {
                const params = new URLSearchParams({ playerId: activeRoomSession.playerId });
                if (peekTargetPlayerId) {
                    params.set('peekPlayerId', peekTargetPlayerId);
                }
                const res = await fetch(
                    `/api/rooms/${encodeURIComponent(activeRoomSession.roomCode)}/state?${params.toString()}`
                );
                if (res.status === 401 || res.status === 404) {
                    isActive = false;
                    setIsRoomActive(false);
                    setGameError('This saved room is no longer available. Forget it or join another room.');
                    return;
                }
                if (!res.ok) throw new Error(`HTTP error! status: ${res.status}`);
                const state = await res.json();
                if (!isActive || requestedVersion !== roomStateVersion.current) return;

                commitRoomState(state, false);
                setGameError('');
            } catch (err) {
                if (isActive) {
                    console.error('Room state refresh failed:', err);
                }
            } finally {
                if (isActive) {
                    timeoutId = window.setTimeout(refreshRoom, 1200);
                }
            }
        };

        refreshRoom();
        return () => {
            isActive = false;
            window.clearTimeout(timeoutId);
        };
    }, [activeRoomSession, peekTargetPlayerId]);

    const getPlayerNameById = useCallback((pid, fallbackRole = '') => {
        if (pid) {
            const found = players.find(p => String(p?.playerId ?? p?.PlayerId ?? '').toLowerCase() === String(pid).toLowerCase());
            if (found?.name || found?.Name) return found.name || found.Name;
        }
        if (fallbackRole === 'creator') return roomState?.creatorName || 'Player 1';
        if (fallbackRole === 'joiner') return roomState?.joinerName || 'Player 2';
        return 'Opponent';
    }, [players, roomState?.creatorName, roomState?.joinerName]);

    const currentMyScore = Number(roomState?.myScore ?? meSeat?.score ?? meSeat?.Score ?? 0);
    const currentMyBonus = Number(roomState?.myBonusPoints ?? roomState?.MyBonusPoints ?? meSeat?.bonusPoints ?? meSeat?.BonusPoints ?? 0);
    useEffect(() => {
        if (!activeRoomSession) {
            prevMyScoreRef.current = 0;
            setCorrectGuessPopup(null);
            return;
        }
        if (currentMyScore > prevMyScoreRef.current && roomState?.status === 'Playing') {
            const earnedPoints = currentMyScore - prevMyScoreRef.current;
            const formattedEarnedPoints = formatScore(earnedPoints);
            const guessedTarget = pendingGuessTargetIdRef.current || selectedGuessTargetId;
            if (guessedTarget) {
                setMySolvedIds(prev => (
                    prev.some(id => id.toLowerCase() === String(guessedTarget).toLowerCase())
                        ? prev
                        : [...prev, String(guessedTarget)]
                ));
            }
            pendingGuessTargetIdRef.current = '';
            setCorrectGuessPopup({
                id: Date.now(),
                title: `Correct guess! +${formattedEarnedPoints} point${earnedPoints === 1 ? '' : 's'}`,
                subtitle: isMysteryDetective && currentMyBonus > 0
                    ? 'Includes speed deduction bonus! Turn passed to the next player.'
                    : 'Turn passed to the next player.',
            });
        }
        prevMyScoreRef.current = currentMyScore;
    }, [activeRoomSession, currentMyScore, currentMyBonus, isMysteryDetective, roomState?.status, selectedGuessTargetId]);

    useEffect(() => {
        if (!correctGuessPopup) return;
        const timer = window.setTimeout(() => setCorrectGuessPopup(null), WRONG_GUESS_POPUP_MS);
        return () => window.clearTimeout(timer);
    }, [correctGuessPopup]);

    useEffect(() => {
        const wrongGuessId = roomState?.lastWrongGuessId ?? roomState?.LastWrongGuessId ?? null;
        if (!activeRoomSession || !wrongGuessId) {
            if (!activeRoomSession) lastSeenWrongGuessIdRef.current = null;
            return;
        }

        if (wrongGuessId === lastSeenWrongGuessIdRef.current) return;
        lastSeenWrongGuessIdRef.current = wrongGuessId;
        pendingGuessTargetIdRef.current = '';

        const role = roomState?.role || activeRoomSession?.role;
        const guesserPlayerId = roomState?.lastWrongGuessByPlayerId ?? roomState?.LastWrongGuessByPlayerId ?? '';
        const guesserRole = roomState?.lastWrongGuessByRole ?? roomState?.LastWrongGuessByRole ?? '';
        const iGuessedWrong = guesserPlayerId && myPlayerId
            ? String(guesserPlayerId).toLowerCase() === String(myPlayerId).toLowerCase()
            : Boolean(role && guesserRole && role === guesserRole);

        const guesserName = getPlayerNameById(guesserPlayerId, guesserRole);
        const nextTurnPlayerId = roomState?.currentTurnPlayerId ?? roomState?.CurrentTurnPlayerId ?? '';
        const nextTurnRole = roomState?.currentTurnRole || 'creator';
        const nextTurnName = getPlayerNameById(nextTurnPlayerId, nextTurnRole);

        const guessedName = roomState?.lastWrongGuessCardName ?? roomState?.LastWrongGuessCardName ?? 'that character';
        const guessedImage = roomState?.lastWrongGuessCardImageUrl ?? roomState?.LastWrongGuessCardImageUrl ?? '';
        const penaltyNote = isMysteryDetective ? ' (-0.5 pts)' : '';

        setWrongGuessPopup({
            id: wrongGuessId,
            guessedName,
            guessedImage,
            title: iGuessedWrong
                ? `Wrong guess — ${guessedName}${penaltyNote}`
                : `${guesserName} guessed ${guessedName} — Wrong!${penaltyNote}`,
            subtitle: iGuessedWrong
                ? `${nextTurnName}'s turn to ask or guess.`
                : 'Your turn to ask or guess.',
        });
    }, [
        activeRoomSession,
        getPlayerNameById,
        isMysteryDetective,
        myPlayerId,
        players,
        roomState?.lastWrongGuessId,
        roomState?.LastWrongGuessId,
        roomState?.lastWrongGuessByPlayerId,
        roomState?.LastWrongGuessByPlayerId,
        roomState?.lastWrongGuessByRole,
        roomState?.LastWrongGuessByRole,
        roomState?.lastWrongGuessCardName,
        roomState?.LastWrongGuessCardName,
        roomState?.lastWrongGuessCardImageUrl,
        roomState?.LastWrongGuessCardImageUrl,
        roomState?.currentTurnPlayerId,
        roomState?.CurrentTurnPlayerId,
        roomState?.currentTurnRole,
        roomState?.creatorName,
        roomState?.joinerName,
        roomState?.role,
    ]);

    useEffect(() => {
        if (!wrongGuessPopup) return;
        const timer = window.setTimeout(() => setWrongGuessPopup(null), WRONG_GUESS_POPUP_MS);
        return () => window.clearTimeout(timer);
    }, [wrongGuessPopup]);

    useEffect(() => {
        const history = Array.isArray(roomState?.questionHistory) ? roomState.questionHistory : [];
        const myQuestions = history.filter(isQuestionAskedByMe);

        if (!activeRoomSession || myQuestions.length === 0) {
            prevMyHistoryCountRef.current = 0;
            if (!activeRoomSession) setAnswerPopup(null);
            return;
        }

        if (myQuestions.length > prevMyHistoryCountRef.current) {
            const latest = myQuestions[myQuestions.length - 1];
            const rawAnswer = latest?.answer ?? latest?.Answer ?? '';
            const isTrue = String(rawAnswer).toLowerCase() === 'true';
            const targetId = latest?.targetPlayerId ?? latest?.TargetPlayerId ?? '';
            const opponentLabel = latest?.targetPlayerName
                || latest?.TargetPlayerName
                || (targetId
                    ? getPlayerNameById(targetId)
                    : opponents.length === 1
                        ? (opponents[0]?.name || opponents[0]?.Name || 'Opponent')
                        : 'Opponent');

            setAnswerPopup({
                id: Date.now(),
                question: latest?.question ?? latest?.Question ?? '',
                answerLabel: isTrue ? 'TRUE' : 'FALSE',
                isTrue,
                opponentName: opponentLabel,
            });
        }

        prevMyHistoryCountRef.current = myQuestions.length;
    }, [
        roomState?.questionHistory,
        myPlayerId,
        myRole,
        players,
        opponents,
        activeRoomSession,
        getPlayerNameById,
        isQuestionAskedByMe,
    ]);

    useEffect(() => {
        if (!answerPopup) return;
        const timer = window.setTimeout(() => setAnswerPopup(null), POPUP_DURATION_MS);
        return () => window.clearTimeout(timer);
    }, [answerPopup]);

    const applyRoomState = (state) => {
        if (!state || typeof state !== 'object') return;
        setGameError('');
        commitRoomState(state, true);
    };

    const enterRoom = (membership) => {
        if (membership?.needsSetup) {
            setIsRoomActive(false);
            setGameError('');
            setIsConfiguringRoom(true);
            return;
        }

        const session = { ...membership, playerName: currentUser };
        roomStateVersion.current += 1;
        latestRoomStateRef.current = null;
        lastRoundNumberRef.current = null;
        prevMyHistoryCountRef.current = 0;
        lastSeenWrongGuessIdRef.current = null;
        lastSeenBystanderKeyRef.current = '';
        prevMyScoreRef.current = 0;
        pendingWrongGuessCardRef.current = null;
        pendingGuessTargetIdRef.current = '';
        localStorage.setItem(ROOM_SESSION_KEY, JSON.stringify(session));
        setIsConfiguringRoom(false);
        setIsRoomActive(true);
        setRoomSession(session);
        setRoomState(membership?.room ?? null);
        setDismissedPromptKey('');
        setCopiedRoomCode(false);
        setMySolvedIds([]);
        setSelectedCategory('');
        setSelectedQuestionTargetId('');
        setSelectedGuessTargetId('');
        setPeekTargetPlayerId('');
        setCards([]);
        setSelectedTargetId(null);
        setWinningCard(null);
        setShowOpponentDeckModal(false);
        setAnswerPopup(null);
        setWrongGuessPopup(null);
        setCorrectGuessPopup(null);
        setBystanderQuestionPopup(null);
        setGameError('');
    };

    const handleConfirmRoomSetup = async ({ playersCount, gameMode: chosenMode }) => {
        if (!currentUser || isSubmitting) return;
        const effectiveCount = chosenMode === 'TeamGuessWho' ? 4 : playersCount;
        setIsSubmitting(true);
        setGameError('');
        try {
            const res = await authFetch('/api/rooms', {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    playerName: currentUser,
                    maxPlayers: effectiveCount,
                    targetPlayerCount: effectiveCount,
                    gameMode: chosenMode,
                }),
            });

            const data = await res.json().catch(() => ({}));
            if (!res.ok) {
                throw new Error(data.message || data.error || 'Could not create room.');
            }

            const roomCode = data.roomCode ?? data.RoomCode ?? data.room?.roomCode ?? data.room?.RoomCode ?? '';
            const playerId = data.playerId ?? data.PlayerId ?? '';
            const role = data.role ?? data.Role ?? 'creator';
            const initialRoom = {
                ...(data.room ?? data.Room ?? {}),
                status: (data.room ?? data.Room)?.status ?? 'WaitingForPlayer',
                maxPlayers: effectiveCount,
                targetPlayerCount: effectiveCount,
                gameMode: chosenMode,
                GameMode: chosenMode,
            };

            setConfiguredSettings({ playersCount: effectiveCount, gameMode: chosenMode });

            const session = {
                roomCode,
                playerId,
                role,
                playerName: currentUser,
            };
            roomStateVersion.current += 1;
            latestRoomStateRef.current = initialRoom;
            lastRoundNumberRef.current = null;
            prevMyHistoryCountRef.current = 0;
            lastSeenWrongGuessIdRef.current = null;
            lastSeenBystanderKeyRef.current = '';
            prevMyScoreRef.current = 0;
            pendingWrongGuessCardRef.current = null;
            pendingGuessTargetIdRef.current = '';
            localStorage.setItem(ROOM_SESSION_KEY, JSON.stringify(session));
            setIsConfiguringRoom(false);
            setIsRoomActive(true);
            setRoomSession(session);
            setRoomState(initialRoom);
            setDismissedPromptKey('');
            setCopiedRoomCode(false);
            setMySolvedIds([]);
        } catch (err) {
            setGameError(err?.message || 'Could not create room.');
        } finally {
            setIsSubmitting(false);
        }
    };

    const handleSwitchTeam = async (targetTeamKey = '') => {
        if (!activeRoomSession || isSubmitting) return;
        setIsSubmitting(true);
        try {
            const res = await fetch(`/api/rooms/${encodeURIComponent(activeRoomSession.roomCode)}/switch-team`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    playerId: activeRoomSession.playerId,
                    ...(targetTeamKey ? { teamKey: targetTeamKey } : {}),
                }),
            });
            if (!res.ok) throw new Error(await res.text());
            applyRoomState(await res.json());
        } catch (err) {
            setGameError(err?.message || 'Could not switch team.');
        } finally {
            setIsSubmitting(false);
        }
    };

    const leaveRoom = (keepSession = false) => {
        roomStateVersion.current += 1;
        latestRoomStateRef.current = null;
        lastRoundNumberRef.current = null;
        prevMyHistoryCountRef.current = 0;
        lastSeenWrongGuessIdRef.current = null;
        lastSeenBystanderKeyRef.current = '';
        prevMyScoreRef.current = 0;
        pendingWrongGuessCardRef.current = null;
        pendingGuessTargetIdRef.current = '';
        if (!keepSession) {
            localStorage.removeItem(ROOM_SESSION_KEY);
            setRoomSession(null);
        }
        setIsConfiguringRoom(false);
        setIsRoomActive(false);
        setRoomState(null);
        setDismissedPromptKey('');
        setCopiedRoomCode(false);
        setMySolvedIds([]);
        setSelectedCategory('');
        setSelectedQuestionTargetId('');
        setSelectedGuessTargetId('');
        setPeekTargetPlayerId('');
        setCards([]);
        setSelectedTargetId(null);
        setWinningCard(null);
        setQuestionInput('');
        setShowOpponentDeckModal(false);
        setAnswerPopup(null);
        setWrongGuessPopup(null);
        setCorrectGuessPopup(null);
        setBystanderQuestionPopup(null);
        setGameError('');
    };

    const copyRoomCode = async () => {
        const roomCode = activeRoomSession?.roomCode;
        if (!roomCode) return;

        try {
            if (navigator.clipboard?.writeText) {
                await navigator.clipboard.writeText(roomCode);
            } else {
                const textArea = document.createElement('textarea');
                textArea.value = roomCode;
                textArea.style.position = 'fixed';
                textArea.style.opacity = '0';
                document.body.appendChild(textArea);
                textArea.select();
                const copied = document.execCommand('copy');
                textArea.remove();
                if (!copied) throw new Error('Copy is not supported');
            }

            setCopiedRoomCode(true);
            window.setTimeout(() => setCopiedRoomCode(false), 2000);
        } catch {
            setGameError('Could not copy the room code.');
        }
    };

    const resumeRoomSession = () => {
        if (!savedRoomSession) return;
        roomStateVersion.current += 1;
        latestRoomStateRef.current = null;
        lastRoundNumberRef.current = null;
        setRoomState(null);
        setGameError('');
        setIsRoomActive(true);
    };

    const forgetRoomSession = () => {
        roomStateVersion.current += 1;
        localStorage.removeItem(ROOM_SESSION_KEY);
        setRoomSession(null);
        setRoomState(null);
        setIsRoomActive(false);
        setGameError('');
    };

    const openStatistics = async () => {
        setShowStatistics(true);
        setIsLoadingStatistics(true);
        setStatisticsError('');
        try {
            const response = await authFetch('/api/player-stats/me');
            const data = await response.json().catch(() => ({}));
            if (!response.ok) {
                if (response.status === 401) {
                    throw new Error('Your sign-in has expired. Log in again to view your statistics.');
                }
                throw new Error(data.detail || data.message || 'Could not load player statistics.');
            }
            setPlayerStats(data);
        } catch (error) {
            console.error('Player statistics could not be loaded:', error);
            setPlayerStats(null);
            setStatisticsError(error?.message || 'Could not load player statistics.');
        } finally {
            setIsLoadingStatistics(false);
        }
    };

    const handleStartMatch = async () => {
        if (!activeRoomSession) return;
        setIsSubmitting(true);
        try {
            const res = await fetch(`/api/rooms/${encodeURIComponent(activeRoomSession.roomCode)}/start`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ playerId: activeRoomSession.playerId }),
            });
            if (!res.ok) throw new Error(await res.text());
            applyRoomState(await res.json());
        } catch (err) {
            setGameError(err?.message || 'Could not start match.');
        } finally {
            setIsSubmitting(false);
        }
    };

    const handleProposeCategory = async (category, boardSize = null) => {
        if (!activeRoomSession) return;
        const st = roomState?.status;
        if ((st !== 'WaitingForCategory' && st !== 'CategoryProposed') || roomState?.category) {
            return;
        }
        try {
            const res = await fetch(`/api/rooms/${encodeURIComponent(activeRoomSession.roomCode)}/category/propose`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    playerId: activeRoomSession.playerId,
                    category,
                    boardSize,
                }),
            });
            if (!res.ok) throw new Error(await res.text());
            applyRoomState(await res.json());
        } catch (err) {
            setGameError(err?.message || 'Proposal failed.');
        }
    };

    const handleRespondCategory = async (accept) => {
        if (!activeRoomSession) return;
        const st = roomState?.status;
        if (st !== 'CategoryProposed' || roomState?.category) {
            return;
        }
        try {
            const res = await fetch(`/api/rooms/${encodeURIComponent(activeRoomSession.roomCode)}/category/respond`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ playerId: activeRoomSession.playerId, accept }),
            });
            if (!res.ok) throw new Error(await res.text());
            applyRoomState(await res.json());
        } catch (err) {
            setGameError(err?.message || 'Response failed.');
        }
    };

    const handleConfirmSecretCard = async (card) => {
        const targetIdToSend = card?.id ?? selectedTargetId;
        const activeCat = roomState?.category || selectedCategory;
        if (
            !targetIdToSend ||
            !activeRoomSession ||
            !activeCat ||
            roomState?.status !== 'SelectingTarget' ||
            roomState?.hasSelectedTarget ||
            isSubmitting
        ) {
            return;
        }
        setSelectedTargetId(String(targetIdToSend));
        setIsSubmitting(true);
        try {
            const res = await fetch(`/api/rooms/${encodeURIComponent(activeRoomSession.roomCode)}/select-target`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    playerId: activeRoomSession.playerId,
                    category: activeCat,
                    targetId: String(targetIdToSend),
                }),
            });
            if (!res.ok) throw new Error(await res.text());
            applyRoomState(await res.json());
        } catch (err) {
            setGameError(err?.message || 'Target selection failed.');
        } finally {
            setIsSubmitting(false);
        }
    };

    const handleSendQuestion = async () => {
        const question = questionInput.trim();
        if (!question || !activeRoomSession) return;
        setIsSubmitting(true);
        try {
            const res = await fetch(`/api/rooms/${encodeURIComponent(activeRoomSession.roomCode)}/questions`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    playerId: activeRoomSession.playerId,
                    questionText: question,
                    targetPlayerId: isMysteryDetective ? null : (selectedQuestionTargetId || null),
                }),
            });
            if (!res.ok) throw new Error(await res.text());
            applyRoomState(await res.json());
            setQuestionInput('');
        } catch (err) {
            setGameError(err?.message || 'Question submission failed.');
        } finally {
            setIsSubmitting(false);
        }
    };

    const handleAnswerQuestion = async (isTrue) => {
        if (!activeRoomSession) return;
        setIsSubmitting(true);
        try {
            const res = await fetch(`/api/rooms/${encodeURIComponent(activeRoomSession.roomCode)}/answers`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ playerId: activeRoomSession.playerId, isTrue }),
            });
            if (!res.ok) throw new Error(await res.text());
            applyRoomState(await res.json());
        } catch (err) {
            setGameError(err?.message || 'Answer submission failed.');
        } finally {
            setIsSubmitting(false);
        }
    };

    const handleGuessSubmit = async (selectedCard) => {
        if (!activeRoomSession || !selectedCard) return;
        const role = roomState?.role || activeRoomSession?.role;
        const turnPlayerId = roomState?.currentTurnPlayerId ?? roomState?.CurrentTurnPlayerId ?? '';
        const turnRole = roomState?.currentTurnRole || 'creator';
        const isMyTurnNow = turnPlayerId && myPlayerId
            ? String(turnPlayerId).toLowerCase() === String(myPlayerId).toLowerCase()
            : turnRole === role;

        if (roomState?.status !== 'Playing' || !isMyTurnNow || roomState?.pendingQuestion) {
            setGameError('You can only make a guess on your own turn when no question is pending.');
            setShowGuessModal(false);
            return;
        }

        const guessTargetId = selectedGuessTargetId || (opponents.length === 1
            ? String(opponents[0]?.playerId ?? opponents[0]?.PlayerId ?? '')
            : '');

        setIsSubmitting(true);
        pendingWrongGuessCardRef.current = selectedCard;
        pendingGuessTargetIdRef.current = guessTargetId;
        try {
            const res = await fetch(`/api/rooms/${encodeURIComponent(activeRoomSession.roomCode)}/guess`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({
                    playerId: activeRoomSession.playerId,
                    cardId: selectedCard.id,
                    targetPlayerId: guessTargetId || null,
                }),
            });
            if (!res.ok) {
                pendingWrongGuessCardRef.current = null;
                pendingGuessTargetIdRef.current = '';
                throw new Error(await res.text());
            }
            const nextState = await res.json();
            const prevScore = Number(roomState?.myScore ?? meSeat?.score ?? meSeat?.Score ?? 0);
            const nextScore = Number(nextState?.myScore ?? 0);
            if (guessTargetId && (nextScore > prevScore || nextState?.status === 'GameOver')) {
                setMySolvedIds(prev => (
                    prev.some(id => id.toLowerCase() === String(guessTargetId).toLowerCase())
                        ? prev
                        : [...prev, String(guessTargetId)]
                ));
            }
            applyRoomState(nextState);
            setShowGuessModal(false);

            if (nextState?.status === 'GameOver') {
                setWinningCard(selectedCard);
            }
            pendingWrongGuessCardRef.current = null;
        } catch (err) {
            setGameError(err?.message || 'Guess submission failed.');
        } finally {
            setIsSubmitting(false);
        }
    };

    const toggleFlip = async (cardId) => {
        if (!activeRoomSession) return;
        const id = String(cardId);
        const pendingFlips = pendingFlipsRef.current;
        const currentCard = cards.find(card => card.id === id);
        const currentlyFlipped = pendingFlips.has(id)
            ? pendingFlips.get(id).desired
            : Boolean(currentCard?.isFlipped);
        const desired = !currentlyFlipped;
        pendingFlips.set(id, { desired, inFlight: (pendingFlips.get(id)?.inFlight ?? 0) + 1 });
        roomStateVersion.current += 1;
        setCards(prev => prev.map(card => (card.id === id ? { ...card, isFlipped: desired } : card)));

        const settle = () => {
            const entry = pendingFlips.get(id);
            if (!entry) return;
            if (entry.inFlight <= 1) {
                pendingFlips.delete(id);
            } else {
                pendingFlips.set(id, { ...entry, inFlight: entry.inFlight - 1 });
            }
        };

        try {
            const res = await fetch(`/api/rooms/${encodeURIComponent(activeRoomSession.roomCode)}/cards/flip`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ playerId: activeRoomSession.playerId, cardId: id }),
            });
            if (!res.ok) throw new Error(await res.text());
            const state = await res.json();
            settle();
            applyRoomState(state);
        } catch (err) {
            settle();
            roomStateVersion.current += 1;
            setGameError(err?.message || 'Card flip failed.');
        }
    };

    const resetBoard = async () => {
        if (!activeRoomSession) return;
        setIsSubmitting(true);
        try {
            const res = await fetch(
                `/api/rooms/${encodeURIComponent(activeRoomSession.roomCode)}/reset?playerId=${encodeURIComponent(activeRoomSession.playerId)}`,
                { method: 'POST' }
            );
            if (!res.ok) throw new Error(await res.text());
            applyRoomState(await res.json());
        } catch (err) {
            setGameError(err?.message || 'Could not reset the board.');
        } finally {
            setIsSubmitting(false);
        }
    };

    const handleRequestRematch = async () => {
        if (!activeRoomSession) return;
        setIsSubmitting(true);
        try {
            const res = await fetch(`/api/rooms/${encodeURIComponent(activeRoomSession.roomCode)}/rematch`, {
                method: 'POST',
                headers: { 'Content-Type': 'application/json' },
                body: JSON.stringify({ playerId: activeRoomSession.playerId }),
            });
            if (!res.ok) throw new Error(await res.text());
            applyRoomState(await res.json());
        } catch (err) {
            setGameError(err?.message || 'Could not request a rematch.');
        } finally {
            setIsSubmitting(false);
        }
    };

    const safeCards = Array.isArray(cards) ? cards : [];
    const roomStatus = roomState?.status;
    const isGameOver = roomStatus === 'GameOver';
    const isPlaying = roomStatus === 'Playing';
    const isPickingTarget = roomStatus === 'SelectingTarget';
    const isPickingCategory =
        !isGameOver &&
        !isPickingTarget &&
        !isPlaying &&
        (roomStatus === 'WaitingForCategory' || roomStatus === 'CategoryProposed');
    const canShowRoomChat =
        Boolean(activeRoomSession) &&
        !isGameOver &&
        (isPickingCategory || isPickingTarget || isPlaying);
    const hasSelectedTarget = Boolean(roomState?.hasSelectedTarget);

    const rematchAcceptedIds = new Set(
        (roomState?.rematchAcceptedPlayerIds ?? roomState?.RematchAcceptedPlayerIds ?? []).map(String)
    );
    const rematchAcceptedByMe = myPlayerId
        ? rematchAcceptedIds.has(String(myPlayerId))
        : (myRole === 'creator' ? roomState?.rematchCreatorAccepted : roomState?.rematchJoinerAccepted);
    const rematchAcceptedCount = players.length > 0
        ? players.filter(p => rematchAcceptedIds.has(String(p?.playerId ?? p?.PlayerId ?? ''))).length
        : ((roomState?.rematchCreatorAccepted ? 1 : 0) + (roomState?.rematchJoinerAccepted ? 1 : 0));
    const totalPlayersCount = Math.max(players.length, roomState?.playersCount ?? (isTeamMode ? 4 : 2));

    const currentTurnPlayerId = roomState?.currentTurnPlayerId ?? roomState?.CurrentTurnPlayerId ?? '';
    const currentTurnRole = roomState?.currentTurnRole || 'creator';
    const isMyTurn = currentTurnPlayerId && myPlayerId
        ? String(currentTurnPlayerId).toLowerCase() === String(myPlayerId).toLowerCase()
        : currentTurnRole === myRole;

    const pendingQuestionText = roomState?.pendingQuestion ?? roomState?.PendingQuestion ?? '';
    const pendingAskerId = roomState?.pendingQuestionAskedByPlayerId ?? roomState?.PendingQuestionAskedByPlayerId ?? '';
    const pendingTargetId = roomState?.pendingQuestionTargetPlayerId ?? roomState?.PendingQuestionTargetPlayerId ?? '';
    const pendingTargetIds = (roomState?.pendingQuestionTargetPlayerIds ?? roomState?.PendingQuestionTargetPlayerIds ?? []).map(String);
    const pendingAnsweredIds = new Set(
        (roomState?.pendingQuestionAnsweredPlayerIds ?? roomState?.PendingQuestionAnsweredPlayerIds ?? []).map(String)
    );
    const pendingAnswers = roomState?.pendingQuestionAnswers ?? roomState?.PendingQuestionAnswers ?? [];

    const effectivePendingTargetIds = pendingTargetIds.length > 0
        ? pendingTargetIds
        : (pendingTargetId ? [String(pendingTargetId)] : []);

    const iAskedPending = pendingAskerId && myPlayerId
        ? String(pendingAskerId).toLowerCase() === String(myPlayerId).toLowerCase()
        : roomState?.pendingQuestionAskedByRole === myRole;

    const iAmTargetedForPending = effectivePendingTargetIds.length > 0
        ? effectivePendingTargetIds.some(id => id.toLowerCase() === String(myPlayerId).toLowerCase())
        : (!pendingTargetId || String(pendingTargetId).toLowerCase() === String(myPlayerId).toLowerCase());

    const alreadyAnsweredPending = Boolean(myPlayerId) &&
        Array.from(pendingAnsweredIds).some(id => id.toLowerCase() === String(myPlayerId).toLowerCase());

    const isMyPendingAnswer = Boolean(pendingQuestionText) &&
        !iAskedPending &&
        iAmTargetedForPending &&
        !alreadyAnsweredPending;

    const myGuessedIds = new Set(Array.from(normalizedMyGuessedIds));
    const solvedOpponentCount = opponents.filter(o => isOpponentGuessedByMe(o)).length;
    const hasRemainingGuessTargets = opponents.length === 0
        ? true
        : solvedOpponentCount < opponents.length;

    const canMakeGuess =
        isPlaying &&
        !isGameOver &&
        isMyTurn &&
        !pendingQuestionText &&
        hasRemainingGuessTargets;

    const activeTurnName = getPlayerNameById(currentTurnPlayerId, currentTurnRole);
    const pendingResponderNames = effectivePendingTargetIds
        .map(id => getPlayerNameById(id))
        .filter(Boolean);
    const pendingTargetName = pendingResponderNames.length > 0
        ? pendingResponderNames.join(', ')
        : getPlayerNameById(pendingTargetId);
    const pendingAskerName = getPlayerNameById(pendingAskerId, roomState?.pendingQuestionAskedByRole);
    const selectedQuestionTargetName = getPlayerNameById(selectedQuestionTargetId);
    const selectedGuessTargetName = getPlayerNameById(selectedGuessTargetId);

    const isBystanderInMultiPlayerClassic =
        isPlaying &&
        !isMysteryDetective &&
        players.length > 2 &&
        Boolean(pendingQuestionText) &&
        !iAskedPending &&
        !iAmTargetedForPending;

    useEffect(() => {
        if (!activeRoomSession || !isBystanderInMultiPlayerClassic || !pendingQuestionText) {
            if (!pendingQuestionText) {
                lastSeenBystanderKeyRef.current = '';
            }
            setBystanderQuestionPopup(null);
            return;
        }

        const promptKey = `${roomState?.roundNumber ?? 1}:${pendingAskerId}:${pendingTargetId}:${pendingQuestionText}`;
        if (promptKey === lastSeenBystanderKeyRef.current) return;
        lastSeenBystanderKeyRef.current = promptKey;

        setBystanderQuestionPopup({
            id: Date.now(),
            askerName: pendingAskerName || 'A player',
            targetName: pendingTargetName || 'an opponent',
            question: pendingQuestionText,
        });
    }, [
        activeRoomSession,
        isBystanderInMultiPlayerClassic,
        pendingAskerId,
        pendingAskerName,
        pendingQuestionText,
        pendingTargetId,
        pendingTargetName,
        roomState?.roundNumber,
    ]);

    useEffect(() => {
        if (!bystanderQuestionPopup) return;
        const timer = window.setTimeout(() => setBystanderQuestionPopup(null), BYSTANDER_POPUP_MS);
        return () => window.clearTimeout(timer);
    }, [bystanderQuestionPopup]);

    if (!currentUser) {
        return (
            <div className="game-app">
                <header className="game-header"><h1 className="game-title">GUESS WHO?</h1></header>
                <Auth onLoginSuccess={setCurrentUser} />
            </div>
        );
    }

    const turnStatus = pendingQuestionText
        ? isMyPendingAnswer
            ? {
                tone: 'answer',
                headline: 'Your answer is needed',
                detail: `${pendingAskerName || 'A player'} asked: “${pendingQuestionText}”`,
            }
            : iAskedPending
                ? {
                    tone: 'waiting',
                    headline: `Waiting for ${pendingTargetName || 'your opponent'}`,
                    detail: `Answering your question: “${pendingQuestionText}”`,
                }
                : alreadyAnsweredPending
                    ? {
                        tone: 'waiting',
                        headline: 'Answer sent',
                        detail: `Waiting for the other players on “${pendingQuestionText}”`,
                    }
                    : {
                        tone: 'others',
                        headline: `${pendingTargetName || 'Opponent'} is answering`,
                        detail: `${pendingAskerName || 'A player'} asked: “${pendingQuestionText}”`,
                    }
        : isMyTurn
            ? {
                tone: 'mine',
                headline: 'Your turn',
                detail: 'Ask a yes/no question or make a guess',
            }
            : {
                tone: 'others',
                headline: `${activeTurnName}'s turn`,
                detail: 'Deciding whether to ask a question or make a guess',
            };

    const totalCardsCount = roomState?.boardSize ?? roomState?.totalCardsCount ?? safeCards.length;
    const myOpenCount = meSeat?.openCardsCount ?? meSeat?.OpenCardsCount ?? (
        myRole === 'creator'
            ? (roomState?.creatorOpenCardsCount ?? totalCardsCount)
            : (roomState?.joinerOpenCardsCount ?? totalCardsCount)
    );

    const activePeekOpponent = opponents.find(
        o => String(o?.playerId ?? o?.PlayerId ?? '').toLowerCase() === String(peekTargetPlayerId).toLowerCase()
    ) || opponents[0];
    const peekOpponentId = String(activePeekOpponent?.playerId ?? activePeekOpponent?.PlayerId ?? '');
    const peekOpponentIdLower = peekOpponentId.toLowerCase();
    const peekOpponentName = activePeekOpponent?.name || activePeekOpponent?.Name || 'Opponent';
    const rawOpponentOpenCount = activePeekOpponent?.openCardsCount ?? activePeekOpponent?.OpenCardsCount;
    const peekOpponentOpenCount = typeof rawOpponentOpenCount === 'number'
        ? rawOpponentOpenCount
        : totalCardsCount;

    const rawOpponentFlipIds = roomState?.opponentFlippedCardIds ?? roomState?.OpponentFlippedCardIds;
    const flipIdsByPlayer =
        roomState?.opponentFlippedCardIdsByPlayerId
        ?? roomState?.OpponentFlippedCardIdsByPlayerId
        ?? roomState?.playerFlippedCardIds
        ?? roomState?.PlayerFlippedCardIds
        ?? null;

    const matchedMapFlipIds = flipIdsByPlayer && typeof flipIdsByPlayer === 'object'
        ? (
            flipIdsByPlayer[peekOpponentId]
            ?? flipIdsByPlayer[peekOpponentIdLower]
            ?? Object.entries(flipIdsByPlayer).find(
                ([k]) => String(k).toLowerCase() === peekOpponentIdLower
            )?.[1]
        )
        : null;

    const seatFlipIds =
        activePeekOpponent?.flippedCardIds
        ?? activePeekOpponent?.FlippedCardIds
        ?? activePeekOpponent?.eliminatedCardIds
        ?? activePeekOpponent?.EliminatedCardIds
        ?? null;

    const isPrimaryOpponent =
        opponents.length > 0 &&
        peekOpponentIdLower === String(opponents[0]?.playerId ?? opponents[0]?.PlayerId ?? '').toLowerCase();

    const hasExplicitFlipIds = Array.isArray(seatFlipIds)
        || Array.isArray(matchedMapFlipIds)
        || (isPrimaryOpponent && Array.isArray(rawOpponentFlipIds));

    const resolvedPeekFlipIds = Array.isArray(seatFlipIds)
        ? seatFlipIds
        : Array.isArray(matchedMapFlipIds)
            ? matchedMapFlipIds
            : (isPrimaryOpponent && Array.isArray(rawOpponentFlipIds) ? rawOpponentFlipIds : []);

    const opponentFlippedSet = new Set(resolvedPeekFlipIds.map(String));
    const peekEliminatedCount = typeof rawOpponentOpenCount === 'number'
        ? Math.max(0, totalCardsCount - peekOpponentOpenCount)
        : (hasExplicitFlipIds ? resolvedPeekFlipIds.length : 0);

    const peekCards = safeCards.map(c => ({
        ...c,
        isFlipped: hasExplicitFlipIds ? opponentFlippedSet.has(String(c.id)) : false,
    }));
    const peekEliminatedIds = peekCards.filter(c => c.isFlipped).map(c => c.id);

    const rawHistory = Array.isArray(roomState?.questionHistory) ? roomState.questionHistory : [];
    const visibleHistory = rawHistory.filter(isQuestionVisibleInHistory);
    const myFilteredHistory = visibleHistory.filter(isQuestionAskedByMe);
    const historyForDisplay = isTeamMode ? visibleHistory : myFilteredHistory;

    const rawMyTarget =
        roomState?.myTargetCard
        ?? roomState?.MyTargetCard
        ?? roomState?.opponentGuessTargetCard
        ?? roomState?.OpponentGuessTargetCard
        ?? null;
    const mySecretCardName = rawMyTarget?.name ?? rawMyTarget?.Name ?? 'Your Secret Card';
    const mySecretCardImage = rawMyTarget?.imageUrl ?? rawMyTarget?.ImageUrl ?? '';

    const activeAnswerPromptKey = isMyPendingAnswer && pendingQuestionText
        ? `${roomState?.roundNumber ?? 1}:${pendingAskerId}:${pendingQuestionText}`
        : '';
    const showAnswerTargetPopup = Boolean(activeAnswerPromptKey) && dismissedPromptKey !== activeAnswerPromptKey;

    const winnerTeamKey = normalizeTeamKey(roomState?.winnerTeamKey ?? roomState?.WinnerTeamKey ?? '');
    const winnerPlayerId = roomState?.winnerPlayerId ?? roomState?.WinnerPlayerId ?? '';
    const inferredWinnerTeamKey =
        winnerTeamKey || (isTeamMode ? normalizeTeamKey(roomState?.winnerName ?? roomState?.WinnerName ?? '') : '');
    const didIWin = isTeamMode
        ? Boolean(inferredWinnerTeamKey && myTeamKey && inferredWinnerTeamKey === myTeamKey)
        : winnerPlayerId && myPlayerId
            ? String(winnerPlayerId).toLowerCase() === String(myPlayerId).toLowerCase()
            : Boolean(roomState?.winnerRole && myRole && roomState.winnerRole === myRole);
    const winnerLabel = (isTeamMode && inferredWinnerTeamKey)
        ? getTeamDisplayName(inferredWinnerTeamKey)
        : (roomState?.winnerName
            || roomState?.WinnerName
            || getPlayerNameById(winnerPlayerId, roomState?.winnerRole)
            || (didIWin ? currentUser : 'Opponent'));

    const revealedTargets = Array.isArray(roomState?.revealedOpponentTargets)
        ? roomState.revealedOpponentTargets
        : [];

    const serverMyTargetId = rawMyTarget?.id ?? rawMyTarget?.Id ?? null;
    const effectiveSelectedTargetId = hasSelectedTarget
        ? (serverMyTargetId ?? selectedTargetId)
        : selectedTargetId;

    const revealedByPlayerId = new Map(
        revealedTargets.map(t => [
            String(t?.playerId ?? t?.PlayerId ?? '').toLowerCase(),
            t?.targetCard ?? t?.TargetCard ?? null,
        ])
    );

    const explicitGuessedIdsFromServer = new Set(
        (Array.isArray(serverMyGuessedIds) ? serverMyGuessedIds : []).map(id => String(id).toLowerCase())
    );
    const locallyGuessedIds = new Set(mySolvedIds.map(id => String(id).toLowerCase()));

    const orderedGameOverPlayers = players.length > 0
        ? players
        : [
            { playerId: myRole === 'creator' ? myPlayerId : 'opp', name: roomState?.creatorName || 'Player 1', role: 'creator', seatIndex: 0, score: 0 },
            { playerId: myRole === 'joiner' ? myPlayerId : 'opp', name: roomState?.joinerName || 'Player 2', role: 'joiner', seatIndex: 1, score: 0 },
        ];

    const gameOverReveals = orderedGameOverPlayers.map((p, idx) => {
        const pid = String(p?.playerId ?? p?.PlayerId ?? idx);
        const pidLower = pid.toLowerCase();
        const isMe = myPlayerId
            ? pidLower === String(myPlayerId).toLowerCase()
            : (p?.role ?? p?.Role) === myRole;
        const pTeam = normalizeTeamKey(p?.teamKey ?? p?.TeamKey);
        const isMyTeammate = !isMe && isTeamMode && myTeamKey && pTeam === myTeamKey;

        const isGuessedByMe = !isMe && !isMyTeammate && (
            explicitGuessedIdsFromServer.has(pidLower)
            || locallyGuessedIds.has(pidLower)
            || (isTeamMode && normalizedMyGuessedIds.has(pidLower))
        );

        const playerScore = isMe
            ? (roomState?.myScore ?? p?.score ?? p?.Score ?? 0)
            : (p?.score ?? p?.Score ?? 0);

        const card = isMe
            ? rawMyTarget
            : (revealedByPlayerId.get(pidLower)
                ?? (orderedGameOverPlayers.length === 2
                    ? (roomState?.opponentTargetCard ?? roomState?.OpponentTargetCard ?? (didIWin ? winningCard : null))
                    : null));

        return {
            playerId: pid,
            playerName: p?.name ?? p?.Name ?? `Player ${idx + 1}`,
            teamKey: pTeam,
            teamLabel: getTeamDisplayName(pTeam),
            isMe,
            isMyTeammate,
            isGuessedByMe,
            score: playerScore,
            cardName: card?.name ?? card?.Name ?? 'Unknown',
            cardImage: card?.imageUrl ?? card?.ImageUrl ?? '',
        };
    });

    const targetPlayerCount =
        roomState?.targetPlayerCount
        ?? roomState?.TargetPlayerCount
        ?? (isTeamMode ? 4 : configuredSettings.playersCount)
        ?? 2;
    const isHost = Boolean(meSeat?.isHost ?? meSeat?.IsHost ?? myRole === 'creator');
    const canStartEarly = !isTeamMode && isHost && players.length >= 2 && players.length < targetPlayerCount;

    const scoreboardPlayers = players.length > 0
        ? players
        : [
            { playerId: 'p1', name: roomState?.creatorName || 'Player 1', score: 0, bonusPoints: 0, openCardsCount: roomState?.creatorOpenCardsCount ?? 0, isCurrentTurn: currentTurnRole === 'creator' },
            { playerId: 'p2', name: roomState?.joinerName || 'Player 2', score: 0, bonusPoints: 0, openCardsCount: roomState?.joinerOpenCardsCount ?? 0, isCurrentTurn: currentTurnRole === 'joiner' },
        ];

    const teamAScore = roomState?.teamAScore ?? roomState?.TeamAScore;
    const teamBScore = roomState?.teamBScore ?? roomState?.TeamBScore;

    return (
        <div className="game-app">
            {showAnswerTargetPopup && (
                <div
                    className="answer-modal-backdrop"
                    role="dialog"
                    aria-modal="true"
                    aria-label="Answer the question"
                >
                    <div className="panel answer-modal">
                        <div className="answer-modal__header">
                            <h2>Answer the question</h2>
                            <p>
                                {pendingAskerName
                                    ? `${pendingAskerName} is waiting for your answer.`
                                    : 'Your opponent is waiting for your answer.'}
                            </p>
                        </div>

                        <div className="answer-modal__target-card">
                            {mySecretCardImage ? (
                                <img
                                    src={mySecretCardImage}
                                    alt={mySecretCardName}
                                    className="answer-modal__img"
                                />
                            ) : (
                                <div className="answer-modal__img-placeholder">TARGET</div>
                            )}
                            <div>
                                <div className="answer-modal__target-label">Your Secret Target:</div>
                                <strong className="answer-modal__target-name">{mySecretCardName}</strong>
                            </div>
                        </div>

                        <div className="answer-modal__question-box">
                            <div className="answer-modal__question-label">Question Received</div>
                            <div className="answer-modal__question-text">
                                &ldquo;{pendingQuestionText}&rdquo;
                            </div>
                        </div>

                        <div className="answer-modal__actions">
                            <button
                                type="button"
                                disabled={isSubmitting}
                                onClick={() => {
                                    setDismissedPromptKey(activeAnswerPromptKey);
                                    handleAnswerQuestion(true);
                                }}
                                className="answer-modal__btn answer-modal__btn--true"
                            >
                                True
                            </button>
                            <button
                                type="button"
                                disabled={isSubmitting}
                                onClick={() => {
                                    setDismissedPromptKey(activeAnswerPromptKey);
                                    handleAnswerQuestion(false);
                                }}
                                className="answer-modal__btn answer-modal__btn--false"
                            >
                                False
                            </button>
                        </div>
                    </div>
                </div>
            )}

            {bystanderQuestionPopup && (
                <div
                    key={bystanderQuestionPopup.id}
                    className="answer-popup answer-popup--true"
                    role="status"
                    aria-live="polite"
                >
                    <div className="answer-popup__header">
                        <span className="answer-popup__tag">LIVE TURN</span>
                        <button
                            type="button"
                            className="answer-popup__close"
                            onClick={() => setBystanderQuestionPopup(null)}
                            aria-label="Close question notification pop-up"
                        >
                            ✕
                        </button>
                    </div>

                    <div className="answer-popup__body">
                        <span className="answer-popup__verdict">ASKED</span>
                        <div className="answer-popup__details">
                            <strong>
                                {bystanderQuestionPopup.askerName} asked {bystanderQuestionPopup.targetName}:
                            </strong>
                            <p>&ldquo;{bystanderQuestionPopup.question}&rdquo;</p>
                            <p className="popup-subnote">
                                Waiting for answer — game will move on shortly.
                            </p>
                        </div>
                    </div>

                    <div className="answer-popup__footer">
                        <button
                            type="button"
                            className="answer-popup__ack"
                            onClick={() => setBystanderQuestionPopup(null)}
                        >
                            Got it
                        </button>
                    </div>

                    <div className="answer-popup__progress-track" aria-hidden="true">
                        <div className="answer-popup__progress-bar" />
                    </div>
                </div>
            )}

            {correctGuessPopup && (
                <div
                    key={correctGuessPopup.id}
                    className="answer-popup answer-popup--true"
                    role="alertdialog"
                    aria-live="assertive"
                >
                    <div className="answer-popup__header">
                        <span className="answer-popup__tag">POINT SCORED</span>
                        <button
                            type="button"
                            className="answer-popup__close"
                            onClick={() => setCorrectGuessPopup(null)}
                            aria-label="Close correct guess pop-up"
                        >
                            ✕
                        </button>
                    </div>
                    <div className="answer-popup__body">
                        <span className="answer-popup__verdict">+PT</span>
                        <div className="answer-popup__details">
                            <strong>{correctGuessPopup.title}</strong>
                            <p>{correctGuessPopup.subtitle}</p>
                        </div>
                    </div>
                    <div className="answer-popup__footer">
                        <button
                            type="button"
                            className="answer-popup__ack"
                            onClick={() => setCorrectGuessPopup(null)}
                        >
                            Got it
                        </button>
                    </div>
                    <div className="answer-popup__progress-track" aria-hidden="true">
                        <div className="answer-popup__progress-bar wrong-guess-popup__progress-bar" />
                    </div>
                </div>
            )}

            {wrongGuessPopup && (
                <div
                    key={wrongGuessPopup.id}
                    className={`answer-popup answer-popup--false wrong-guess-popup ${answerPopup ? 'wrong-guess-popup--stacked' : ''}`}
                    role="alertdialog"
                    aria-live="assertive"
                >
                    <div className="answer-popup__header">
                        <span className="answer-popup__tag">WRONG GUESS</span>
                        <button
                            type="button"
                            className="answer-popup__close"
                            onClick={() => setWrongGuessPopup(null)}
                            aria-label="Close wrong guess pop-up"
                        >
                            ✕
                        </button>
                    </div>

                    <div className="wrong-guess-popup__body">
                        <div className="wrong-guess-popup__thumb-wrap">
                            {wrongGuessPopup.guessedImage ? (
                                <img
                                    src={wrongGuessPopup.guessedImage}
                                    alt={wrongGuessPopup.guessedName}
                                    className="wrong-guess-popup__thumb"
                                />
                            ) : (
                                <span className="answer-popup__verdict">WRONG</span>
                            )}
                        </div>

                        <div className="answer-popup__details">
                            <strong>{wrongGuessPopup.title}</strong>
                            <p>{wrongGuessPopup.subtitle}</p>
                        </div>
                    </div>

                    <div className="answer-popup__footer">
                        <button
                            type="button"
                            className="answer-popup__ack"
                            onClick={() => setWrongGuessPopup(null)}
                        >
                            Got it
                        </button>
                    </div>

                    <div className="answer-popup__progress-track" aria-hidden="true">
                        <div className="answer-popup__progress-bar wrong-guess-popup__progress-bar" />
                    </div>
                </div>
            )}

            {answerPopup && (
                <div
                    key={answerPopup.id}
                    className={`answer-popup ${answerPopup.isTrue ? 'answer-popup--true' : 'answer-popup--false'}`}
                    role="alertdialog"
                    aria-live="assertive"
                >
                    <div className="answer-popup__header">
                        <span className="answer-popup__tag">OPPONENT ANSWERED</span>
                        <button
                            type="button"
                            className="answer-popup__close"
                            onClick={() => setAnswerPopup(null)}
                            aria-label="Close answer pop-up"
                        >
                            ✕
                        </button>
                    </div>

                    <div className="answer-popup__body">
                        <span className="answer-popup__verdict">
                            {answerPopup.answerLabel}
                        </span>
                        <div className="answer-popup__details">
                            <strong>{answerPopup.opponentName} replied:</strong>
                            <p>&ldquo;{answerPopup.question}&rdquo;</p>
                        </div>
                    </div>

                    <div className="answer-popup__footer">
                        <button
                            type="button"
                            className="answer-popup__ack"
                            onClick={() => setAnswerPopup(null)}
                        >
                            Got it
                        </button>
                    </div>

                    <div className="answer-popup__progress-track" aria-hidden="true">
                        <div className="answer-popup__progress-bar" />
                    </div>
                </div>
            )}

            <div className="game-nav-bar">
                <div className="nav-left-group">
                    {activeRoomSession && (
                        <>
                            <button
                                type="button"
                                className="reset-board-btn statistics-trigger"
                                onClick={openStatistics}
                            >
                                <span className="statistics-trigger__icon" aria-hidden="true">📊</span>
                                <span>My Stats</span>
                            </button>
                            {isPlaying && (
                                <button type="button" className="reset-board-btn" onClick={resetBoard} disabled={isSubmitting}>
                                    Reset Board
                                </button>
                            )}
                            <button type="button" className="reset-board-btn" onClick={() => leaveRoom(true)}>
                                Back to Lobby
                            </button>
                        </>
                    )}
                </div>

                <div className="nav-right-group">
                    <span className="profile-badge">
                        {currentUser}{isTeamMode && myTeamLabel ? ` (${myTeamLabel})` : ''}
                    </span>
                    <button
                        type="button"
                        className="change-deck-btn"
                        onClick={() => {
                            setShowStatistics(false);
                            setPlayerStats(null);
                            setStatisticsError('');
                            setIsRoomActive(false);
                            setIsConfiguringRoom(false);
                            logoutUser();
                            setCurrentUser(null);
                        }}
                    >
                        Log Out
                    </button>
                </div>
            </div>

            {isPlaying ? (
                <section className="match-hud" aria-label="Match status">
                    {isTeamMode && (typeof teamAScore === 'number' || typeof teamBScore === 'number') && (
                        <div className="team-scores-bar">
                            <span className="deck-count-pill">Team A: {formatScore(teamAScore ?? 0)}</span>
                            <span className="deck-count-pill">Team B: {formatScore(teamBScore ?? 0)}</span>
                            {teammateTargetCard && (
                                <span className="deck-count-pill">
                                    Partner ({teammateName || 'Teammate'}) Card: {teammateTargetCard?.name ?? teammateTargetCard?.Name}
                                </span>
                            )}
                        </div>
                    )}

                    <div className="vs-scoreboard vs-scoreboard--multi">
                        {scoreboardPlayers.map((player, idx) => {
                            const pid = String(player?.playerId ?? player?.PlayerId ?? idx);
                            const pname = player?.name ?? player?.Name ?? `Player ${idx + 1}`;
                            const pTeam = getTeamDisplayName(player?.teamKey ?? player?.TeamKey);
                            const pscore = formatScore(player?.score ?? player?.Score ?? 0);
                            const pbonus = Number(player?.bonusPoints ?? player?.BonusPoints ?? 0);
                            const popen = player?.openCardsCount ?? player?.OpenCardsCount ?? 0;
                            const isActiveSeat = Boolean(player?.isCurrentTurn ?? player?.IsCurrentTurn);
                            const isMeSeat = myPlayerId && pid.toLowerCase() === String(myPlayerId).toLowerCase();
                            const isGuessedByMe = !isMeSeat && normalizedMyGuessedIds.has(pid.toLowerCase());
                            const isAnsweringSeat = Boolean(pendingQuestionText) &&
                                effectivePendingTargetIds.some(id => id.toLowerCase() === pid.toLowerCase()) &&
                                !Array.from(pendingAnsweredIds).some(id => id.toLowerCase() === pid.toLowerCase());

                            return (
                                <div
                                    key={pid}
                                    className={[
                                        'vs-player-card',
                                        isActiveSeat ? 'vs-player-card--active' : '',
                                        isAnsweringSeat ? 'vs-player-card--answering' : '',
                                        isGuessedByMe ? 'vs-player-card--solved' : '',
                                    ].filter(Boolean).join(' ')}
                                >
                                    <div className="vs-player-card__top">
                                        <span className="vs-player-name">
                                            {pname} {isMeSeat ? '(You)' : ''} {pTeam ? `• ${pTeam}` : ''}
                                        </span>
                                        <div className="vs-player-badges">
                                            {isGuessedByMe && (
                                                <span className="vs-solved-badge" title="Your team already guessed this opponent's secret card">
                                                    Guessed ✓
                                                </span>
                                            )}
                                            {isActiveSeat && (
                                                <span className="vs-turn-indicator">
                                                    {pendingQuestionText ? 'Waiting' : 'Asking'}
                                                </span>
                                            )}
                                            {isAnsweringSeat && (
                                                <span className="vs-turn-indicator vs-turn-indicator--answering">
                                                    Answering
                                                </span>
                                            )}
                                        </div>
                                    </div>
                                    <div className="vs-player-meta">
                                        {!isEveryoneVsEveryone && (
                                            <span className="vs-player-score">
                                                Score: <strong>{pscore}</strong>
                                                {pbonus > 0 && (
                                                    <span className="bonus-points-badge">+{formatScore(pbonus)} Bonus</span>
                                                )}
                                            </span>
                                        )}
                                        <span className="vs-card-count">{popen} / {totalCardsCount} open</span>
                                    </div>
                                </div>
                            );
                        })}
                    </div>

                    <TurnStatusBar
                        deadlineAt={roomState?.turnDeadlineAt}
                        clockOffsetMs={clockOffsetMs}
                        totalSeconds={MAX_TURN_SECONDS}
                        headline={turnStatus.headline}
                        detail={turnStatus.detail}
                        tone={turnStatus.tone}
                    />
                </section>
            ) : (
                <header className="game-header"><h1 className="game-title">GUESS WHO?</h1></header>
            )}

            {gameError && <p className="game-error" role="alert">{gameError}</p>}

            {canShowRoomChat && (
                <RoomChat
                    key={`${activeRoomSession.roomCode}:${activeRoomSession.playerId}`}
                    roomCode={activeRoomSession.roomCode}
                    playerId={activeRoomSession.playerId}
                    playerName={currentUser}
                    myRole={myRole}
                    isTeamMode={isTeamMode}
                    teamLabel={myTeamLabel}
                />
            )}

            {isGameOver ? (
                <section
                    className={`panel game-over-panel ${didIWin ? 'game-over-panel--victory' : 'game-over-panel--defeat'}`}
                    role="region"
                    aria-label="Game Over Summary"
                >
                    <div className="game-over-badge">
                        {didIWin ? 'YOU WIN' : 'GAME OVER'}
                    </div>

                    <h2 className="game-over-title">
                        {didIWin ? 'Victory!' : `${winnerLabel} Won!`}
                    </h2>

                    <p className="game-over-subtitle">
                        {isTeamMode
                            ? (didIWin
                                ? 'Your team guessed both rival secret cards first!'
                                : `${winnerLabel} guessed both rival secret cards first.`)
                            : isMysteryDetective
                                ? (didIWin
                                    ? 'You solved every opponent\'s secret target first!'
                                    : `${winnerLabel} solved every opponent's secret target first.`)
                                : (didIWin
                                    ? 'You guessed all opponents\' secret characters!'
                                    : `${winnerLabel} guessed all opponents' secret characters.`)}
                    </p>

                    <div className="game-over-rematch" aria-live="polite">
                        <button
                            type="button"
                            className="primary-button"
                            onClick={handleRequestRematch}
                            disabled={Boolean(rematchAcceptedByMe) || isSubmitting}
                        >
                            {rematchAcceptedByMe
                                ? `Waiting for others (${rematchAcceptedCount}/${totalPlayersCount})...`
                                : `Rematch (${rematchAcceptedCount}/${totalPlayersCount})`}
                        </button>
                    </div>

                    {isTeamMode ? (
                        <div className="game-over-teams">
                            {[
                                { key: 'teamA', label: 'Team A' },
                                { key: 'teamB', label: 'Team B' },
                            ].map((teamCol, colIdx) => {
                                const members = gameOverReveals.filter((entry, idx) =>
                                    entry.teamKey
                                        ? entry.teamKey === teamCol.key
                                        : (colIdx === 0 ? idx < 2 : idx >= 2)
                                );
                                const isMyTeamCol = myTeamKey === teamCol.key;
                                const isWinnerCol = inferredWinnerTeamKey === teamCol.key;

                                return (
                                    <div
                                        key={teamCol.key}
                                        className={`game-over-team-col ${
                                            isWinnerCol ? 'game-over-team-col--winner' : ''
                                        } ${isMyTeamCol ? 'game-over-team-col--mine' : ''}`}
                                    >
                                        <div className="game-over-team-col__header">
                                            <h3>
                                                {teamCol.label}
                                                {isMyTeamCol ? ' (Your Team)' : ''}
                                            </h3>
                                            {isWinnerCol && (
                                                <span className="game-over-team-col__badge">Winner</span>
                                            )}
                                        </div>

                                        <div className="game-over-reveals game-over-reveals--team">
                                            {members.map((entry) => {
                                                const statusLabel = entry.isMe
                                                    ? 'Your Secret Character'
                                                    : entry.isMyTeammate
                                                        ? 'Teammate Secret Character'
                                                        : entry.isGuessedByMe
                                                            ? 'Guessed ✓'
                                                            : 'Not Guessed';

                                                return (
                                                    <div
                                                        key={entry.playerId}
                                                        className={`game-over-reveal ${
                                                            entry.isMe || entry.isMyTeammate
                                                                ? 'game-over-reveal--neutral'
                                                                : entry.isGuessedByMe
                                                                    ? 'game-over-reveal--guessed'
                                                                    : 'game-over-reveal--unguessed'
                                                        }`}
                                                    >
                                                        <span className="game-over-reveal__player">
                                                            {entry.isMe ? `${entry.playerName} (You)` : entry.playerName}
                                                        </span>
                                                        <div className="game-over-reveal__meta">
                                                            <span
                                                                className={`game-over-reveal__label ${
                                                                    !entry.isMe && !entry.isMyTeammate
                                                                        ? (entry.isGuessedByMe
                                                                            ? 'game-over-reveal__label--solved'
                                                                            : 'game-over-reveal__label--unsolved')
                                                                        : ''
                                                                }`}
                                                            >
                                                                {statusLabel}
                                                            </span>
                                                        </div>
                                                        <div className="game-over-reveal__card">
                                                            {entry.cardImage && (
                                                                <img
                                                                    src={entry.cardImage}
                                                                    alt={entry.cardName}
                                                                    className="game-over-reveal__img"
                                                                />
                                                            )}
                                                            <span className="game-over-reveal__name">
                                                                {entry.cardName}
                                                            </span>
                                                        </div>
                                                    </div>
                                                );
                                            })}
                                        </div>
                                    </div>
                                );
                            })}
                        </div>
                    ) : (
                        <div
                            className={`game-over-reveals ${gameOverReveals.length > 2 ? 'game-over-reveals--multi' : ''}`}
                        >
                            {gameOverReveals.map((entry) => {
                                const statusLabel = entry.isMe
                                    ? 'Your Secret Character'
                                    : entry.isMyTeammate
                                        ? 'Teammate Secret Character'
                                        : entry.isGuessedByMe
                                            ? 'Guessed ✓'
                                            : 'Not Guessed';
                                const numericScore = Number(entry.score ?? 0);

                                return (
                                    <div
                                        key={entry.playerId}
                                        className={`game-over-reveal ${
                                            entry.isMe || entry.isMyTeammate
                                                ? 'game-over-reveal--neutral'
                                                : entry.isGuessedByMe
                                                    ? 'game-over-reveal--guessed'
                                                    : 'game-over-reveal--unguessed'
                                        }`}
                                    >
                                        <span className="game-over-reveal__player">
                                            {entry.isMe ? `${entry.playerName} (You)` : entry.playerName}
                                        </span>
                                        <div className="game-over-reveal__meta">
                                            {!isEveryoneVsEveryone && (
                                                <span className="game-over-reveal__score">
                                                    {formatScore(entry.score)} {numericScore === 1 ? 'pt' : 'pts'}
                                                </span>
                                            )}
                                            <span
                                                className={`game-over-reveal__label ${
                                                    !entry.isMe && !entry.isMyTeammate
                                                        ? (entry.isGuessedByMe
                                                            ? 'game-over-reveal__label--solved'
                                                            : 'game-over-reveal__label--unsolved')
                                                        : ''
                                                }`}
                                            >
                                                {statusLabel}
                                            </span>
                                        </div>
                                        <div className="game-over-reveal__card">
                                            {entry.cardImage && (
                                                <img
                                                    src={entry.cardImage}
                                                    alt={entry.cardName}
                                                    className="game-over-reveal__img"
                                                />
                                            )}
                                            <span className="game-over-reveal__name">
                                                {entry.cardName}
                                            </span>
                                        </div>
                                    </div>
                                );
                            })}
                        </div>
                    )}

                    <div className="game-over-stats-pill">
                        {!isEveryoneVsEveryone && !isTeamMode && (
                            <>
                                <div className="game-over-stats-pill__item">
                                    <span className="game-over-stats-pill__label">Your Score</span>
                                    <strong className="game-over-stats-pill__value">
                                        {formatScore(roomState?.myScore ?? meSeat?.score ?? 0)}
                                    </strong>
                                </div>
                                <span className="game-over-stats-pill__divider" aria-hidden="true" />
                            </>
                        )}
                        <div className="game-over-stats-pill__item">
                            <span className="game-over-stats-pill__label">Questions</span>
                            <strong className="game-over-stats-pill__value">{historyForDisplay.length}</strong>
                        </div>
                        <span className="game-over-stats-pill__divider" aria-hidden="true" />
                        <div className="game-over-stats-pill__item">
                            <span className="game-over-stats-pill__label">Open Cards</span>
                            <strong className="game-over-stats-pill__value">{myOpenCount} / {totalCardsCount}</strong>
                        </div>
                    </div>

                    <div className="game-over-actions">
                        <button
                            type="button"
                            className="reset-board-btn statistics-trigger"
                            onClick={openStatistics}
                        >
                            <span className="statistics-trigger__icon" aria-hidden="true">📊</span>
                            <span>View My Stats</span>
                        </button>
                        <button
                            type="button"
                            className="primary-button"
                            onClick={leaveRoom}
                        >
                            Back to Lobby
                        </button>
                    </div>
                </section>
            ) : isConfiguringRoom && !activeRoomSession ? (
                <RoomSetup
                    hostName={currentUser}
                    initialPlayersCount={configuredSettings.playersCount}
                    initialGameMode={configuredSettings.gameMode}
                    onConfirmSetup={handleConfirmRoomSetup}
                    onBack={() => {
                        setIsConfiguringRoom(false);
                        setGameError('');
                    }}
                    isSubmitting={isSubmitting}
                />
            ) : !activeRoomSession ? (
                <RoomLobby
                    playerName={currentUser}
                    activeSession={savedRoomSession}
                    onRoomReady={enterRoom}
                    onResumeSession={resumeRoomSession}
                    onForgetSession={forgetRoomSession}
                    onOpenStatistics={openStatistics}
                    isLoadingStatistics={isLoadingStatistics}
                    disabled={isSubmitting}
                />
            ) : !roomStatus || roomStatus === 'WaitingForPlayer' ? (
                <section className="panel room-waiting">
                    <h2>
                        {!roomStatus
                            ? 'Syncing room state...'
                            : `Waiting for players (${players.length} / ${targetPlayerCount})`}
                    </h2>
                    <p>
                        Share room code:
                        <strong className="room-waiting__code">{activeRoomSession.roomCode}</strong>
                    </p>
                    {players.length > 0 && (
                        <ul className="room-waiting__roster">
                            {players.map((p, idx) => {
                                const pTeam = getTeamDisplayName(p?.teamKey ?? p?.TeamKey);
                                return (
                                    <li key={p?.playerId ?? p?.PlayerId ?? idx}>
                                        {p?.name ?? p?.Name ?? `Player ${idx + 1}`}{' '}
                                        {pTeam ? `• ${pTeam}` : ''}{' '}
                                        {(p?.isHost ?? p?.IsHost) ? '(Host)' : ''}
                                    </li>
                                );
                            })}
                        </ul>
                    )}
                    <div className="room-waiting__actions">
                        <button
                            type="button"
                            className="reset-board-btn room-waiting__copy"
                            onClick={copyRoomCode}
                        >
                            {copiedRoomCode ? 'Copied!' : 'Copy Code'}
                        </button>
                        {isTeamMode && (
                            <button
                                type="button"
                                className="reset-board-btn"
                                disabled={isSubmitting}
                                onClick={() => handleSwitchTeam()}
                            >
                                Switch Team
                            </button>
                        )}
                        {canStartEarly && (
                            <button
                                type="button"
                                className="primary-button"
                                disabled={isSubmitting}
                                onClick={handleStartMatch}
                            >
                                Start Now with {players.length} Players
                            </button>
                        )}
                    </div>
                </section>
            ) : isPickingCategory ? (
                <CategorySelector
                    categories={categories}
                    proposedCategory={roomState?.proposedCategory ?? roomState?.ProposedCategory}
                    proposedBoardSize={roomState?.proposedBoardSize ?? roomState?.ProposedBoardSize}
                    proposedCategoryByRole={roomState?.proposedCategoryByRole ?? roomState?.ProposedCategoryByRole}
                    proposedCategoryByPlayerId={roomState?.proposedCategoryByPlayerId ?? roomState?.ProposedCategoryByPlayerId}
                    categoryAcceptedPlayerIds={roomState?.categoryAcceptedPlayerIds ?? roomState?.CategoryAcceptedPlayerIds ?? []}
                    hasAcceptedProposedCategory={Boolean(roomState?.hasAcceptedProposedCategory ?? roomState?.HasAcceptedProposedCategory)}
                    players={players}
                    playersCount={roomState?.playersCount ?? roomState?.PlayersCount ?? players.length}
                    targetPlayerCount={roomState?.targetPlayerCount ?? roomState?.TargetPlayerCount ?? targetPlayerCount}
                    playerId={myPlayerId}
                    myRole={myRole}
                    creatorName={roomState?.creatorName ?? roomState?.CreatorName}
                    joinerName={opponentsLabel || roomState?.joinerName || roomState?.JoinerName}
                    disabled={Boolean(roomState?.category)}
                    onProposeCategory={handleProposeCategory}
                    onRespondCategory={handleRespondCategory}
                />
            ) : isPickingTarget ? (
                <SecretCardSelector
                    cards={safeCards}
                    categoryLabel={`${selectedCategory} (${totalCardsCount} shuffled cards)`}
                    selectedCardId={effectiveSelectedTargetId}
                    isLockedIn={hasSelectedTarget || isSubmitting}
                    opponentName={opponentsLabel || 'Opponents'}
                    isTeamMode={isTeamMode}
                    teamLabel={myTeamLabel}
                    teammateName={teammateName}
                    teammateCard={teammateTargetCard}
                    onSelectCard={(card) => {
                        if (!hasSelectedTarget && !isSubmitting) {
                            setSelectedTargetId(card ? String(card.id) : null);
                        }
                    }}
                    onConfirmSecretCard={handleConfirmSecretCard}
                />
            ) : !isPlaying ? (
                <section className="panel waiting-panel">
                    <h2>Syncing room phase ({roomStatus})...</h2>
                    <p>Waiting for the latest room state.</p>
                </section>
            ) : (
                <>
                    <div className="game-action-bar">
                        <span className="game-action-bar__progress">
                            {opponents.length > 1
                                ? `Guessed ${solvedOpponentCount} of ${opponents.length} opponents`
                                : solvedOpponentCount > 0
                                    ? 'Opponent guessed ✓'
                                    : 'Opponent not guessed yet'}
                        </span>

                        <div className="action-cluster action-cluster--peek">
                            {opponents.length > 1 && (
                                <label className="target-picker-inline" htmlFor="peek-target-select">
                                    <span>Peek:</span>
                                    <select
                                        id="peek-target-select"
                                        value={peekTargetPlayerId}
                                        onChange={(e) => setPeekTargetPlayerId(e.target.value)}
                                    >
                                        {opponents.map(o => {
                                            const oid = String(o?.playerId ?? o?.PlayerId ?? '');
                                            const oname = o?.name ?? o?.Name ?? 'Opponent';
                                            return <option key={oid} value={oid}>{oname}</option>;
                                        })}
                                    </select>
                                </label>
                            )}

                            <button
                                type="button"
                                className="peek-deck-btn"
                                onClick={() => setShowOpponentDeckModal(true)}
                            >
                                Peek {peekOpponentName}&apos;s Deck ({peekOpponentOpenCount}/{totalCardsCount})
                            </button>
                        </div>
                    </div>

                    {showOpponentDeckModal && (
                        <div
                            className="deck-peek-backdrop"
                            role="dialog"
                            aria-modal="true"
                            aria-label={`${peekOpponentName}'s card deck peek`}
                            onClick={() => setShowOpponentDeckModal(false)}
                        >
                            <div className="deck-peek-modal" onClick={e => e.stopPropagation()}>
                                <div className="deck-peek-modal__header">
                                    <div>
                                        <span className="deck-peek-badge">READ-ONLY PEEK</span>
                                        <h2>{peekOpponentName}&apos;s Deck</h2>
                                        <p>
                                            <strong>{peekOpponentOpenCount}</strong> open &bull; <strong>{peekEliminatedCount}</strong> eliminated ({totalCardsCount} shuffled cards)
                                            {!hasExplicitFlipIds && peekEliminatedCount > 0 && (
                                                <> &bull; Exact card IDs not provided by server</>
                                            )}
                                        </p>
                                    </div>
                                    <button
                                        type="button"
                                        className="deck-peek-close"
                                        onClick={() => setShowOpponentDeckModal(false)}
                                        aria-label="Close opponent deck peek"
                                    >
                                        ✕
                                    </button>
                                </div>

                                <div className="deck-peek-modal__body">
                                    <CardGrid
                                        key={`peek-${peekOpponentId || peekOpponentName}`}
                                        cards={peekCards}
                                        eliminatedCards={peekEliminatedIds}
                                        canToggleCards={false}
                                        selectedCategory={selectedCategory}
                                        showColumnSwitcher={false}
                                        openCardsCount={peekOpponentOpenCount}
                                    />
                                </div>
                            </div>
                        </div>
                    )}

                    {showGuessModal && canMakeGuess && (
                        <GuessModal
                            opponentCards={safeCards}
                            targetOpponentName={selectedGuessTargetName}
                            onGuessSubmit={handleGuessSubmit}
                            onClose={() => setShowGuessModal(false)}
                        />
                    )}

                    {isMyTurn && !pendingQuestionText ? (
                        <div className="turn-choice">
                            <div className="turn-choice__option turn-choice__option--ask">
                                <div className="turn-choice__heading">
                                    <span className="turn-choice__step">A</span>
                                    <div>
                                        <h2>Ask a question</h2>
                                        <p>
                                            {isMysteryDetective
                                                ? 'Every unguessed rival answers true or false, then the turn passes.'
                                                : 'Your opponent answers yes or no, then the turn passes.'}
                                        </p>
                                    </div>
                                </div>

                                {opponents.length > 1 && !isMysteryDetective && (
                                    <div className="question-target-bar">
                                        <label htmlFor="question-target-select">Ask question to:</label>
                                        <select
                                            id="question-target-select"
                                            value={selectedQuestionTargetId}
                                            onChange={(e) => setSelectedQuestionTargetId(e.target.value)}
                                        >
                                            {opponents.map(o => {
                                                const oid = String(o?.playerId ?? o?.PlayerId ?? '');
                                                const oname = o?.name ?? o?.Name ?? 'Opponent';
                                                return <option key={oid} value={oid}>{oname}</option>;
                                            })}
                                        </select>
                                    </div>
                                )}

                                <QuestionPanel
                                    gameMode={gameMode}
                                    questionInput={questionInput}
                                    pendingQuestion={pendingQuestionText}
                                    players={players}
                                    myPlayerId={myPlayerId}
                                    myRole={myRole}
                                    guessedTargetPlayerIds={Array.from(myGuessedIds)}
                                    isMyTurn={isMyTurn}
                                    isMyTurnToAsk={true}
                                    isMyTurnToAnswer={false}
                                    targetOpponentName={
                                        isMysteryDetective
                                            ? ''
                                            : (opponents.length > 1 ? selectedQuestionTargetName : '')
                                    }
                                    onQuestionChange={setQuestionInput}
                                    onSendQuestion={handleSendQuestion}
                                    disabled={isSubmitting}
                                />
                            </div>

                            <div className="turn-choice__divider" aria-hidden="true"><span>or</span></div>

                            <div className="turn-choice__option turn-choice__option--guess">
                                <div className="turn-choice__heading">
                                    <span className="turn-choice__step">B</span>
                                    <div>
                                        <h2>Make a guess</h2>
                                        <p>
                                            {isMysteryDetective
                                                ? 'Right: +1 point, plus a +1 bonus if you asked 4 or fewer questions. Wrong: −0.5 points and the turn passes.'
                                                : 'Right: that opponent is solved. Wrong: your turn ends.'}
                                        </p>
                                    </div>
                                </div>

                                {opponents.length > 1 && canMakeGuess && (
                                    <label className="target-picker-inline" htmlFor="guess-target-select">
                                        <span>Guess the card of:</span>
                                        <select
                                            id="guess-target-select"
                                            value={selectedGuessTargetId}
                                            onChange={(e) => setSelectedGuessTargetId(e.target.value)}
                                        >
                                            {opponents.map(o => {
                                                const oid = String(o?.playerId ?? o?.PlayerId ?? '');
                                                const oname = o?.name ?? o?.Name ?? 'Opponent';
                                                const isSolved = isOpponentGuessedByMe(o);
                                                return (
                                                    <option key={oid} value={oid} disabled={isSolved}>
                                                        {oname} {isSolved ? '✓ (Guessed)' : ''}
                                                    </option>
                                                );
                                            })}
                                        </select>
                                    </label>
                                )}

                                <button
                                    type="button"
                                    disabled={!canMakeGuess || isSubmitting}
                                    onClick={() => setShowGuessModal(true)}
                                    className={`guess-btn ${canMakeGuess ? 'guess-btn--active' : 'guess-btn--locked'}`}
                                >
                                    {canMakeGuess
                                        ? opponents.length > 1
                                            ? `Guess ${selectedGuessTargetName}'s card`
                                            : 'Guess their card'
                                        : 'All opponents guessed'}
                                </button>
                            </div>
                        </div>
                    ) : isMyPendingAnswer ? (
                        <div className="panel-container">
                            <QuestionPanel
                                gameMode={gameMode}
                                questionInput={questionInput}
                                pendingQuestion={pendingQuestionText}
                                pendingQuestionAskedByPlayerId={pendingAskerId}
                                pendingQuestionAskedByRole={roomState?.pendingQuestionAskedByRole}
                                pendingQuestionTargetPlayerId={pendingTargetId}
                                pendingQuestionTargetPlayerIds={effectivePendingTargetIds}
                                pendingQuestionAnsweredPlayerIds={Array.from(pendingAnsweredIds)}
                                pendingQuestionAnswers={pendingAnswers}
                                players={players}
                                myPlayerId={myPlayerId}
                                myRole={myRole}
                                guessedTargetPlayerIds={Array.from(myGuessedIds)}
                                isMyTurn={isMyTurn}
                                isMyTurnToAsk={isMyTurn && !pendingQuestionText}
                                isMyTurnToAnswer={isMyPendingAnswer}
                                targetOpponentName={
                                    isMysteryDetective
                                        ? ''
                                        : (opponents.length > 1 ? selectedQuestionTargetName : '')
                                }
                                askerName={pendingAskerName}
                                onQuestionChange={setQuestionInput}
                                onSendQuestion={handleSendQuestion}
                                onAnswerQuestion={handleAnswerQuestion}
                                myTargetCard={rawMyTarget}
                                hideInlineAnswerButtons={true}
                                disabled={isSubmitting}
                            />
                        </div>
                    ) : (
                        <section className="panel waiting-panel">
                            <div className="waiting-panel__status">
                                <span className="waiting-panel__dot" aria-hidden="true" />
                                <h2>{isMyTurn ? 'Waiting for Answer' : `${activeTurnName}'s Turn`}</h2>
                            </div>
                            <p>
                                {pendingQuestionText && iAskedPending
                                    ? `Waiting for ${pendingTargetName || 'opponent'} to answer: "${pendingQuestionText}"`
                                    : pendingQuestionText && alreadyAnsweredPending
                                        ? `Your answer is recorded. Waiting for other players on "${pendingQuestionText}".`
                                        : pendingQuestionText && isBystanderInMultiPlayerClassic
                                            ? `${pendingAskerName} asked ${pendingTargetName || 'an opponent'}: "${pendingQuestionText}".`
                                            : pendingQuestionText
                                                ? `${pendingTargetName || 'Opponent'} is answering "${pendingQuestionText}".`
                                                : `${activeTurnName} can ask a question or make a guess now.`}
                            </p>
                            {pendingQuestionText && isBystanderInMultiPlayerClassic && (
                                <p className="waiting-panel__substatus">
                                    Waiting for answer — game will move on shortly.
                                </p>
                            )}
                        </section>
                    )}

                    <QnaHistory
                        qnaHistory={historyForDisplay}
                        players={players}
                        myPlayerId={myPlayerId}
                        gameMode={gameMode}
                    />
                    <CardGrid
                        cards={safeCards}
                        eliminatedCards={safeCards.filter(c => c.isFlipped).map(c => c.id)}
                        onToggleCard={toggleFlip}
                        canToggleCards={true}
                        selectedCategory={selectedCategory}
                        secretCardId={rawMyTarget?.id ?? rawMyTarget?.Id}
                    />
                </>
            )}

            {showStatistics && (
                <StatisticsPanel
                    stats={playerStats}
                    playerName={currentUser}
                    error={statisticsError}
                    isLoading={isLoadingStatistics}
                    onClose={closeStatistics}
                />
            )}
        </div>
    );
}

export default function App() {
    return (
        <ErrorBoundary>
            <GuessWhoContent />
        </ErrorBoundary>
    );
}