// NNCR Response page (Views/Nncr/NncrResponse.cshtml) - supplier-facing, anonymous.
// Config: window.NNCR_RESPONSE_DATA = { responseToken, reportNumber, submitEndpoint, respondentEmail }
// respondentEmail is the contact whose emailed link this is (the server re-checks it on submit).
(function () {
	'use strict';

	var CONFIG = window.NNCR_RESPONSE_DATA || {};
	var BRAND_COLOR = '#c60404';

	function setBadge(text, cls) {
		var badge = document.getElementById('nncrStatusBadge');
		if (!badge) return;
		badge.innerHTML = text; // static markup from this script, no user text
		badge.className = 'main-badge ' + cls;
	}

	function setStatus(text, cls) {
		var el = document.getElementById('submitStatus');
		if (!el) return;
		el.textContent = text || '';
		el.className = 'nncr-submit-status' + (cls ? ' ' + cls : '');
	}

	function showThankYou(remarks, decisionText, dateText) {
		var form = document.getElementById('responseForm');
		var bar = document.getElementById('responseSubmitBar');
		var card = document.getElementById('responseThankYou');
		if (form) form.classList.add('d-none');
		if (bar) bar.classList.add('d-none');
		if (!card) return;

		document.getElementById('thankYouRemarks').textContent = remarks;
		document.getElementById('thankYouDecision').textContent = decisionText;
		document.getElementById('thankYouDate').textContent = dateText;
		card.classList.remove('d-none');
		card.scrollIntoView({ behavior: 'smooth', block: 'start' });
	}

	/* ---------- Attachments (optional) ---------- */
	// Files picked so far; picking again adds to the list instead of replacing it.
	var selectedFiles = [];
	var previewUrls = [];

	function escapeHtml(str) {
		return String(str == null ? '' : str).replace(/[&<>"']/g, function (c) {
			return { '&': '&amp;', '<': '&lt;', '>': '&gt;', '"': '&quot;', "'": '&#39;' }[c];
		});
	}

	function formatBytes(bytes) {
		if (bytes < 1024) return bytes + ' B';
		if (bytes < 1024 * 1024) return (bytes / 1024).toFixed(1) + ' KB';
		return (bytes / (1024 * 1024)).toFixed(1) + ' MB';
	}

	function extensionOf(name) {
		var i = name.lastIndexOf('.');
		return i < 0 ? '' : name.slice(i).toLowerCase();
	}

	function isAllowed(file) {
		var allowed = CONFIG.allowedExtensions;
		return !allowed || allowed.indexOf(extensionOf(file.name)) >= 0;
	}

	function fileIcon(name) {
		var ext = extensionOf(name);
		if (ext === '.pdf') return '📕';
		if (ext === '.doc' || ext === '.docx') return '📄';
		if (ext === '.xls' || ext === '.xlsx' || ext === '.csv') return '📊';
		return '📎';
	}

	function totalBytes() {
		return selectedFiles.reduce(function (sum, f) { return sum + f.size; }, 0);
	}

	function renderAttachments() {
		previewUrls.forEach(function (u) { URL.revokeObjectURL(u); });
		previewUrls = [];

		var empty = document.getElementById('attachmentsEmpty');
		if (empty) empty.style.display = selectedFiles.length ? 'none' : 'block';
		var list = document.getElementById('attachmentsList');
		if (!list) return;

		list.innerHTML = selectedFiles.map(function (f, i) {
			var tooBig = f.size > CONFIG.maxFileBytes;
			var isImage = !!(f.type && f.type.indexOf('image/') === 0) && f.type !== 'image/svg+xml';
			var preview;
			if (isImage) {
				var url = URL.createObjectURL(f);
				previewUrls.push(url);
				preview = '<img src="' + url + '" alt="' + escapeHtml(f.name) + '">';
			} else {
				preview = '<div class="capa-attach-file">' +
					'<span class="capa-attach-ext">' + fileIcon(f.name) + '</span>' +
					'<small>' + escapeHtml(f.name) + '</small></div>';
			}
			return '<div class="col"><div class="capa-attach-thumb">' +
				'<button type="button" class="btn-close" aria-label="Remove" title="Remove" data-remove-index="' + i + '"></button>' +
				preview +
				'<span class="capa-attach-size' + (tooBig ? ' is-error' : '') + '">' + (isImage ? escapeHtml(f.name) + ' &middot; ' : '') + formatBytes(f.size) + (tooBig ? ' &mdash; too large' : '') + '</span>' +
				'</div></div>';
		}).join('');
	}

	function initAttachments() {
		var input = document.getElementById('attachmentsInput');
		var list = document.getElementById('attachmentsList');
		if (!input || !list) return;

		input.addEventListener('change', function () {
			var rejected = [];
			Array.from(input.files).forEach(function (file) {
				if (!isAllowed(file)) { rejected.push(file.name); return; }
				var duplicate = selectedFiles.some(function (f) { return f.name === file.name && f.size === file.size; });
				if (!duplicate) selectedFiles.push(file);
			});
			input.value = ''; // allow picking the same file again after removing it
			renderAttachments();
			if (rejected.length) {
				Swal.fire({
					icon: 'warning',
					title: 'File type not allowed',
					text: 'Only images, PDF, Word, Excel, CSV or text files can be attached. Not added: ' + rejected.join(', '),
					confirmButtonColor: BRAND_COLOR
				});
			}
		});

		list.addEventListener('click', function (e) {
			var btn = e.target.closest('[data-remove-index]');
			if (!btn) return;
			selectedFiles.splice(Number(btn.dataset.removeIndex), 1);
			renderAttachments();
		});
		renderAttachments();
	}

	// Problems with the picked files, as messages (empty = fine).
	function attachmentProblems() {
		var problems = [];
		if (selectedFiles.length > CONFIG.maxFiles) problems.push('Attachments — up to ' + CONFIG.maxFiles + ' files only');
		if (selectedFiles.some(function (f) { return f.size > CONFIG.maxFileBytes; })) {
			problems.push('Attachments — remove the files marked too large (max ' + formatBytes(CONFIG.maxFileBytes) + ' each)');
		}
		if (totalBytes() > CONFIG.maxTotalBytes) problems.push('Attachments — total size is over ' + formatBytes(CONFIG.maxTotalBytes));
		return problems;
	}

	async function submitResponse() {
		var remarksEl = document.getElementById('vendorRemarks');
		var decisionEl = document.getElementById('supplierDecision');
		var dateEl = document.getElementById('responseDate');
		var btn = document.getElementById('submitBtn');

		var remarks = remarksEl.value.trim();
		var decision = decisionEl.value;

		var missing = [];
		remarksEl.classList.toggle('is-invalid', !remarks);
		if (!remarks) missing.push('Remarks');
		attachmentProblems().forEach(function (p) { missing.push(p); });

		if (missing.length > 0) {
			var list = document.createElement('ul');
			list.style.cssText = 'text-align:left;margin:0;padding-left:1.2rem';
			missing.forEach(function (m) {
				var li = document.createElement('li');
				li.textContent = m;
				list.appendChild(li);
			});
			Swal.fire({
				icon: 'warning',
				title: 'Missing required fields',
				html: list,
				confirmButtonColor: BRAND_COLOR
			});
			return;
		}

		var decisionText = decisionEl.options[decisionEl.selectedIndex].text;
		var confirm = await Swal.fire({
			icon: 'question',
			title: 'Submit your response?',
			text: 'Decision: ' + decisionText + '. Once submitted, your response to ' + (CONFIG.reportNumber || 'this NNCR') + ' cannot be changed.',
			showCancelButton: true,
			confirmButtonText: 'Yes, submit',
			cancelButtonText: 'Cancel',
			confirmButtonColor: BRAND_COLOR
		});
		if (!confirm.isConfirmed) return;

		btn.disabled = true;
		btn.textContent = 'Submitting...';
		setStatus('Submitting...', 'text-secondary');

		try {
			// multipart/form-data so the attachments go up with the form fields
			// (no Content-Type header: the browser sets the multipart boundary).
			var data = new FormData();
			data.append('ResponseToken', CONFIG.responseToken);
			data.append('Decision', decision);
			data.append('VendorRemarks', remarks);
			data.append('RespondentEmail', CONFIG.respondentEmail || '');
			selectedFiles.forEach(function (file) { data.append('attachments', file, file.name); });

			var response = await fetch(CONFIG.submitEndpoint, { method: 'POST', body: data });
			var result = await response.json().catch(function () { return null; });

			if (response.ok && result && result.success) {
				setBadge('<i class="fa fa-circle"></i>' + (decision === 'Approve' ? 'Approved' : 'Rejected'), decision === 'Approve' ? 'is-success' : 'is-warning');
				showThankYou(remarks, decisionText, dateEl ? dateEl.value : '');
				Swal.fire({
					icon: result.attachmentError ? 'warning' : 'success',
					title: 'Response submitted',
					text: 'Thank you. Your response has been recorded.' + (result.attachmentError ? ' ' + result.attachmentError : ''),
					confirmButtonColor: BRAND_COLOR
				});
				return;
			}

			var message = (result && result.message) || ('HTTP ' + response.status);
			setStatus('', '');
			await Swal.fire({
				icon: 'error',
				title: 'Could not submit response',
				text: message,
				confirmButtonColor: BRAND_COLOR
			});
			// 409: not open for a response any more (already answered) - reload to show the current state.
			if (response.status === 409) {
				location.reload();
				return;
			}
		} catch (err) {
			setStatus('', '');
			Swal.fire({ icon: 'error', title: 'Network error', text: err.message, confirmButtonColor: BRAND_COLOR });
		}

		btn.disabled = false;
		btn.textContent = 'Submit Response';
	}

	function init() {
		var btn = document.getElementById('submitBtn');
		if (btn) btn.addEventListener('click', submitResponse);
		initAttachments();

		['vendorRemarks'].forEach(function (id) {
			var el = document.getElementById(id);
			if (!el) return;
			var clear = function () { el.classList.remove('is-invalid'); };
			el.addEventListener('input', clear);
			el.addEventListener('change', clear);
		});
	}

	if (document.readyState === 'loading') document.addEventListener('DOMContentLoaded', init);
	else init();
})();
