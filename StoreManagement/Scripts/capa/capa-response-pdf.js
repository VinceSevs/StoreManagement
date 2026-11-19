function capaResponsePdfFormatValue(input) {
	const v = (input.value || '').trim();
	if (input.type === 'date' && v) {
		const d = new Date(v + 'T00:00:00');
		if (!isNaN(d)) return d.toLocaleDateString('en-US', { month: 'short', day: '2-digit', year: 'numeric' });
	}
	return v;
}

// html2canvas clips textarea text to its box and doesn't draw date inputs
// well, so every field in the clone is swapped for a plain div holding the
// value the respondee has typed (read from the live page, not the clone).
function capaResponsePdfFlattenFields(source, clone) {
	const liveFields = source.querySelectorAll('textarea, input:not([type="file"])');
	const cloneFields = clone.querySelectorAll('textarea, input:not([type="file"])');

	cloneFields.forEach((field, i) => {
		const live = liveFields[i] || field;
		const box = document.createElement('div');
		box.className = 'form-control readonly-field';
		box.style.cssText = 'height:auto;min-height:38px;white-space:pre-wrap;word-break:break-word;' +
			'overflow:visible;background:#fff;border:1px solid #000;';
		if (live.type === 'date' || /font-mono/.test(live.className)) box.classList.add('font-mono');
		box.textContent = capaResponsePdfFormatValue(live);
		field.replaceWith(box);
	});
}

// Upload widgets are interactive only. Keep a plain list of the file names
// the respondee has added so the PDF still reflects what will be submitted.
function capaResponsePdfFlattenAttachments(clone) {
	// responseAttachGroups is a top-level const in capa-response.js
	const attach = (typeof responseAttachGroups !== 'undefined') ? responseAttachGroups : null;

	[
		{ gridId: 'rootCauseAttachGrid', key: 'rootCause' },
		{ gridId: 'responseAttachGrid', key: 'general' }
	].forEach(g => {
		const grid = clone.querySelector('#' + g.gridId);
		if (!grid) return;
		const items = attach && attach[g.key] ? attach[g.key].items : [];
		const host = grid.parentElement;

		// the "Add file(s)" row: a direct child of the field that holds the file input
		Array.from(host.children).forEach(child => {
			if (child.querySelector('input[type="file"]')) child.remove();
		});
		grid.remove();

		if (items.length > 0) {
			const note = document.createElement('div');
			note.className = 'capa-muted mt-2';
			note.textContent = 'Attached: ' + items.map(a => a.fileName).join(', ');
			host.appendChild(note);
		}
	});
}

function downloadCapaResponsePdf() {
	const btn = document.getElementById('downloadPdfBtn');
	const source = document.getElementById('capaResponsePrintArea');
	if (!source) return;

	const reference = window.CAPA_RESPONSE_DATA.reportNumber || 'Response';
	const idleHtml = '<i class="fa fa-download"></i> Download PDF';

	btn.disabled = true;
	btn.textContent = 'Generating...';

	const clone = source.cloneNode(true);
	clone.removeAttribute('id');
	clone.classList.add('capa-sheet', 'is-pdf');

	capaResponsePdfFlattenFields(source, clone);
	capaResponsePdfFlattenAttachments(clone);

	clone.querySelectorAll('.attach-thumb-btn').forEach(el => {
		el.removeAttribute('onclick');
		el.style.cursor = 'default';
	});
	clone.querySelectorAll('.capa-notice').forEach(el => { el.style.border = '1px solid #000'; });

	document.body.appendChild(clone);

	const opt = {
		margin: 0.4,
		filename: 'CAR-Response-' + reference + '.pdf',
		image: { type: 'jpeg', quality: 0.98 },
		html2canvas: { scale: 2, useCORS: true },
		jsPDF: { unit: 'in', format: 'letter', orientation: 'portrait' },
		pagebreak: { mode: ['avoid-all', 'css'], avoid: ['.main-form-group', '.attach-thumb-btn', '.main-view-card-header', '.capa-item-title'] }
	};

	html2pdf().set(opt).from(clone).save().then(() => {
		clone.remove();
		btn.disabled = false;
		btn.innerHTML = idleHtml;
	}).catch(err => {
		clone.remove();
		btn.disabled = false;
		btn.innerHTML = idleHtml;
		console.error('PDF generation failed:', err);
		alert('Could not generate PDF: ' + (err && err.message ? err.message : err));
	});
}
