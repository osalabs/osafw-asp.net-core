(() => {
    'use strict';

    const dialog = document.getElementById('fw-app-feedback');
    if (!dialog || typeof dialog.showModal !== 'function') return;

    const find = name => dialog.querySelector('[data-feedback="' + name + '"]');
    const canvas = find('canvas');
    const context = canvas.getContext('2d');
    const message = find('message');
    const annotation = find('annotation');
    const toolButtons = [...dialog.querySelectorAll('[data-tool]')];
    const MAX_MESSAGE = 2400;
    const MAX_AUDIO_MS = 120000;
    const MAX_MARKS = 100;
    let session;

    function status(text, isError = false) {
        find('status').textContent = text;
        find('status').dataset.error = isError;
    }

    function selectTool(tool) {
        session.tool = tool;
        for (const button of toolButtons) {
            button.setAttribute('aria-pressed', String(button.dataset.tool === tool));
        }
        annotation.hidden = tool !== 'text';
    }

    function updateControls() {
        const current = session;
        const busy = Boolean(current.busy);
        const hasImage = Boolean(current.screenshot);
        const hasText = message.value.trim().length > 0 || current.turns.length > 0;
        const hasAudio = Boolean(current.recording || current.clip);
        for (const button of toolButtons) button.disabled = busy || !hasImage;
        annotation.disabled = busy || !hasImage;
        message.readOnly = busy;
        find('undo').disabled = busy || current.marks.length === 0;
        find('remove').disabled = busy || (!hasImage && !current.isCapturing);
        find('mic').disabled = busy || (!current.recording && (!current.canRecord || current.isMicPending));
        find('mic').setAttribute('aria-pressed', String(Boolean(current.recording)));
        find('mic-label').textContent = current.recording ? 'Stop & transcribe' : current.clip ? 'Retry transcription' : 'Start mic';
        find('discard-audio').hidden = !current.clip;
        find('discard-audio').disabled = busy;
        find('ask').disabled = busy || (!message.value.trim() && !hasAudio);
        find('submit').disabled = busy || current.isCapturing || (!hasText && !hasAudio);
        find('cancel').disabled = current.busy === 'delivering';
    }

    function addTurn(role, text) {
        session.turns.push({ role, text });
        const history = find('history');
        const item = document.createElement('p');
        const name = document.createElement('strong');
        name.textContent = role === 'user' ? 'You' : 'AI';
        item.append(name, document.createTextNode(text));
        history.hidden = false;
        history.append(item);
        history.scrollTop = history.scrollHeight;
    }

    function cleanup() {
        if (!session) return;
        const previous = session;
        session = null;
        previous.abort.abort();
        if (previous.recording) stopRecording(previous);
        canvas.width = 1;
        canvas.height = 1;
        dialog.close();
    }

    async function capture(current) {
        try {
            if (!context || typeof window.html2canvas !== 'function') throw new Error();
            const width = document.documentElement.clientWidth;
            const height = document.documentElement.clientHeight;
            const screenshot = await window.html2canvas(document.documentElement, {
                x: window.scrollX,
                y: window.scrollY,
                width,
                height,
                scale: Math.min(1, 2400 / Math.max(width, height)),
                imageTimeout: 3000,
                logging: false,
                ignoreElements: element => element === dialog,
                onclone: clone => {
                    const privateFields = 'input[type="password"], input[autocomplete*="password"], ' +
                        '[autocomplete="one-time-code"], [autocomplete^="cc-"], [data-feedback-private]';
                    for (const element of clone.querySelectorAll(privateFields)) {
                        // Keep geometry so other controls remain aligned with the original page.
                        element.style.setProperty('visibility', 'hidden', 'important');
                        for (const child of element.querySelectorAll('*')) {
                            child.style.setProperty('visibility', 'hidden', 'important');
                        }
                    }
                }
            });

            if (session !== current || !current.isCapturing) return;
            current.screenshot = screenshot;
            canvas.width = screenshot.width;
            canvas.height = screenshot.height;
            canvas.hidden = false;
            find('capture-status').hidden = true;
            draw();
        } catch {
            if (session === current && current.isCapturing) {
                find('capture-status').textContent = 'This page could not be captured. You can still send feedback.';
            }
        } finally {
            if (session === current) {
                current.isCapturing = false;
                updateControls();
            }
        }
    }

    function draw() {
        if (!session.screenshot) return;
        context.drawImage(session.screenshot, 0, 0);
        for (const mark of session.marks) drawMark(mark);
        if (session.pointer) drawMark(session.pointer.mark);
    }

    function drawMark(mark) {
        const size = Math.max(3, canvas.width / 340);
        const [start, ...rest] = mark.points;
        const end = rest.at(-1) || start;
        const dx = end.x - start.x;
        const dy = end.y - start.y;
        context.lineWidth = size;
        context.strokeStyle = '#ff355d';
        context.fillStyle = '#ff355d';
        context.lineCap = 'round';
        context.lineJoin = 'round';

        if (mark.tool === 'redact') {
            context.fillStyle = '#101116';
            context.fillRect(start.x, start.y, dx, dy);
        } else if (mark.tool === 'circle') {
            context.beginPath();
            context.ellipse(start.x + dx / 2, start.y + dy / 2,
                Math.max(Math.abs(dx / 2), 1), Math.max(Math.abs(dy / 2), 1), 0, 0, Math.PI * 2);
            context.stroke();
        } else if (mark.tool === 'text') {
            const fontSize = Math.max(16, size * 4);
            context.font = 'bold ' + fontSize + 'px sans-serif';
            context.textBaseline = 'top';
            const x = Math.min(start.x, canvas.width - fontSize * 3);
            const y = Math.min(start.y, canvas.height - fontSize - 6);
            const textWidth = Math.min(context.measureText(mark.text).width, canvas.width - x - 8);
            context.fillStyle = '#921f37';
            context.fillRect(x, y, textWidth + 8, fontSize + 6);
            context.fillStyle = '#fff';
            context.fillText(mark.text, x + 4, y + 3, textWidth);
        } else {
            context.beginPath();
            context.moveTo(start.x, start.y);
            context.lineTo(start.x + .01, start.y);
            for (const point of rest) context.lineTo(point.x, point.y);
            context.stroke();
        }
    }

    function point(event) {
        const rect = canvas.getBoundingClientRect();
        return {
            x: Math.max(0, Math.min(canvas.width, (event.clientX - rect.left) * canvas.width / rect.width)),
            y: Math.max(0, Math.min(canvas.height, (event.clientY - rect.top) * canvas.height / rect.height))
        };
    }

    canvas.addEventListener('pointerdown', event => {
        if (!session || session.busy || session.pointer || event.button !== 0) return;
        if (session.marks.length >= MAX_MARKS) {
            status('The screenshot has reached its annotation limit.', true);
            return;
        }
        const mark = { tool: session.tool, points: [point(event)] };
        if (mark.tool === 'text') {
            mark.text = annotation.value.trim();
            if (!mark.text) {
                annotation.focus();
                return;
            }
            session.marks.push(mark);
            session.delivery = null;
            draw();
            updateControls();
            return;
        }
        session.pointer = { id: event.pointerId, mark };
        canvas.setPointerCapture(event.pointerId);
        draw();
    });

    canvas.addEventListener('pointermove', event => {
        const pointer = session?.pointer;
        if (pointer?.id !== event.pointerId) return;
        const mark = pointer.mark;
        if (mark.tool === 'pen') {
            if (mark.points.length < 3000) mark.points.push(point(event));
        } else {
            mark.points[1] = point(event);
        }
        draw();
    });

    canvas.addEventListener('pointerup', event => {
        const pointer = session?.pointer;
        if (pointer?.id !== event.pointerId) return;
        pointer.mark.points.push(point(event));
        session.marks.push(pointer.mark);
        session.pointer = null;
        session.delivery = null;
        draw();
        updateControls();
    });

    canvas.addEventListener('lostpointercapture', event => {
        if (session?.pointer?.id !== event.pointerId) return;
        session.pointer = null;
        draw();
    });

    async function post(current, action, fields) {
        const form = new FormData();
        form.set('XSS', dialog.dataset.xss);
        for (const [key, file] of Object.entries(fields)) form.set(key, file, key);
        const response = await fetch(dialog.dataset.url + '/(' + action + ')', {
            method: 'POST',
            headers: { Accept: 'application/json' },
            redirect: 'error',
            signal: current.abort.signal,
            body: form
        });
        const result = await response.json().catch(() => ({}));
        if (response.status === 401 || response.status === 403) {
            throw new Error('Your session may have expired. Copy your notes before opening Feedback again.');
        }
        if (!response.ok || result.success === false) {
            throw new Error(result.message || 'Feedback is temporarily unavailable. Please try again.');
        }
        return result;
    }

    async function startMic(current) {
        if (!current.canRecord || current.recording || current.isMicPending || current.busy) return;
        current.isMicPending = true;
        updateControls();
        let stream;
        try {
            stream = await navigator.mediaDevices.getUserMedia({ audio: true });
            if (session !== current || current.busy) {
                stream.getTracks().forEach(track => track.stop());
                return;
            }

            const recorder = new MediaRecorder(stream);
            const chunks = [];
            const finished = new Promise(resolve => {
                recorder.addEventListener('dataavailable', event => {
                    if (event.data.size > 0) chunks.push(event.data);
                });
                recorder.addEventListener('stop', () => {
                    stream.getTracks().forEach(track => track.stop());
                    resolve(new Blob(chunks, { type: recorder.mimeType || chunks[0]?.type }));
                }, { once: true });
                recorder.addEventListener('error', () => {
                    stream.getTracks().forEach(track => track.stop());
                    resolve(null);
                }, { once: true });
            });
            recorder.start();
            const timer = setTimeout(() => run('Transcribe'), MAX_AUDIO_MS);
            current.recording = { recorder, stream, finished, timer };
            status('Microphone on. Stop to review the transcript, or submit when ready.');
        } catch {
            stream?.getTracks().forEach(track => track.stop());
            if (session === current) status('Microphone unavailable. You can type your feedback.');
        } finally {
            current.isMicPending = false;
            if (session === current) updateControls();
        }
    }

    function stopRecording(current) {
        const { recorder, stream, timer, finished } = current.recording;
        current.recording = null;
        clearTimeout(timer);
        if (recorder.state !== 'inactive') recorder.stop();
        stream.getTracks().forEach(track => track.stop());
        return finished;
    }

    async function transcribe(current) {
        if (current.recording) {
            current.clip = await stopRecording(current);
            if (session === current && !current.clip?.size) {
                status('No audio was captured. You can record again or type your feedback.');
            }
        }
        if (session !== current || !current.clip?.size) return;

        status('Transcribing your voice…');
        const result = await post(current, 'Transcribe', { audio: current.clip });
        if (session !== current) return;
        current.clip = null;
        const text = result.text?.trim();
        if (!text) {
            status('No speech was transcribed. You can try again or type your feedback.');
            return;
        }
        const contents = [message.value.trim(), text].filter(Boolean).join('\n\n');
        message.value = contents.slice(0, MAX_MESSAGE);
        current.delivery = null;
        status(contents.length > MAX_MESSAGE
            ? 'The description reached its length limit. Review the transcript before submitting.'
            : 'Transcript ready. You can edit it before submitting.');
    }

    function report(current) {
        const text = message.value.trim();
        const turns = text ? [...current.turns, { role: 'user', text }] : [...current.turns];
        if (!turns.some(turn => turn.role === 'user')) throw new Error('Describe the issue or idea first.');
        if (turns.length > 24 || turns.reduce((sum, turn) => sum + turn.text.length, 0) > 8000) {
            throw new Error('The discussion is full. Shorten your latest message or submit the existing discussion.');
        }
        return {
            submission_id: crypto.randomUUID(),
            page_path: current.pagePath,
            page_title: current.pageTitle,
            conversation: turns
        };
    }

    function jsonFile(value) {
        return new Blob([JSON.stringify(value)], { type: 'application/json' });
    }

    async function discuss(current) {
        const draft = report(current);
        if (!message.value.trim()) throw new Error('Type or dictate your next message first.');
        if (draft.conversation.length >= 24 ||
            draft.conversation.reduce((sum, turn) => sum + turn.text.length, 0) > 8000 - MAX_MESSAGE) {
            throw new Error('The discussion is full. You can submit the report now.');
        }
        status('AI is reviewing your feedback…');
        const result = await post(current, 'Discuss', { details: jsonFile(draft) });
        if (session !== current) return;
        if (!result.question) throw new Error('AI returned no reply. You can submit your feedback.');
        addTurn('user', message.value.trim());
        addTurn('assistant', result.question);
        message.value = '';
        current.delivery = null;
        status('');
    }

    async function submit(current) {
        if (!current.delivery) {
            status('Preparing your feedback…');
            const draft = report(current);
            const image = current.screenshot && await new Promise(resolve => canvas.toBlob(resolve, 'image/png'));
            if (current.screenshot && !image) throw new Error('Could not export the screenshot. Remove it and try again.');
            if (image?.size > 6 * 1024 * 1024) throw new Error('The screenshot is too large. Remove it and try again.');
            if (session !== current) return;
            try {
                const result = await post(current, 'Prepare', { details: jsonFile(draft) });
                draft.task_title = result.title?.slice(0, 160);
                draft.task_description = result.description?.slice(0, 4000);
            } catch {
                // The receiver still gets the original user text when AI is unavailable.
            }
            if (session !== current) return;
            current.delivery = { details: jsonFile(draft) };
            if (image) current.delivery.screenshot = image;
        }

        current.busy = 'delivering';
        updateControls();
        status('Sending feedback…');
        const result = await post(current, 'Submit', current.delivery);
        if (session !== current) return;
        if (result.success !== true) throw new Error('Could not confirm delivery. You can retry.');
        cleanup();
        window.ToastSuccess('Feedback submitted. Thank you.');
    }

    async function run(action) {
        const current = session;
        if (!current || current.busy) return;
        // A second finger or a keyboard shortcut may submit while a stroke is in progress.
        if (current.pointer) {
            current.pointer = null;
            draw();
        }
        current.busy = action;
        updateControls();
        try {
            await transcribe(current);
            if (session !== current || action === 'Transcribe') return;
            if (action === 'Discuss') await discuss(current);
            if (action === 'Submit') await submit(current);
        } catch (error) {
            if (session === current) status(error.message || 'Feedback is temporarily unavailable.', true);
        } finally {
            if (session === current) {
                current.busy = null;
                updateControls();
            }
        }
    }

    for (const button of toolButtons) {
        button.addEventListener('click', () => {
            selectTool(button.dataset.tool);
            if (session.tool === 'text') annotation.focus();
        });
    }
    find('mic').addEventListener('click', () => {
        if (session.recording || session.clip) run('Transcribe');
        else startMic(session);
    });
    find('discard-audio').addEventListener('click', () => {
        session.clip = null;
        status('Audio discarded. You can still type or record again.');
        updateControls();
    });
    find('ask').addEventListener('click', () => run('Discuss'));
    find('submit').addEventListener('click', () => run('Submit'));
    find('cancel').addEventListener('click', () => {
        cleanup();
    });
    find('undo').addEventListener('click', () => {
        session.marks.pop();
        session.delivery = null;
        draw();
        updateControls();
    });
    find('remove').addEventListener('click', () => {
        session.isCapturing = false;
        session.screenshot = null;
        session.marks = [];
        session.delivery = null;
        canvas.hidden = true;
        find('capture-status').hidden = false;
        find('capture-status').textContent = 'Sending feedback without a screenshot.';
        updateControls();
    });
    message.addEventListener('input', () => {
        session.delivery = null;
        updateControls();
    });
    dialog.addEventListener('cancel', event => {
        event.preventDefault();
        if (session?.busy !== 'delivering') {
            cleanup();
        }
    });
    window.addEventListener('pagehide', cleanup);

    document.addEventListener('click', event => {
        const trigger = event.target.closest('[data-app-feedback-open]');
        if (!trigger || session) return;
        session = {
            abort: new AbortController(),
            isCapturing: true,
            canRecord: Boolean(navigator.mediaDevices?.getUserMedia && window.MediaRecorder),
            pagePath: location.pathname,
            pageTitle: document.title,
            marks: [],
            turns: []
        };
        message.value = '';
        annotation.value = '';
        canvas.hidden = true;
        find('capture-status').hidden = false;
        find('capture-status').textContent = 'Capturing the current page…';
        find('history').replaceChildren();
        find('history').hidden = true;
        status('');
        selectTool('pen');
        updateControls();
        capture(session);
        dialog.showModal();
        if (session.canRecord) startMic(session);
        else status('Microphone unavailable. You can type your feedback.');
    });

    for (const button of document.querySelectorAll('[data-app-feedback-open]')) {
        button.disabled = false;
    }
})();
