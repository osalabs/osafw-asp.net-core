/*
  misc client utils for the osafw framework
  www.osalabs.com/osafw
  (c) 2009-2026 Oleg Savchuk www.osalabs.com
*/

window.fw={
  HTML_LOADING: '<div class="d-flex flex-column justify-content-center align-items-center text-center py-5 px-4" style="min-height: 14rem;">'
    + '<div class="spinner-border text-primary mb-3" role="status" aria-hidden="true"></div>'
    + '<div class="fw-semibold">Loading...</div>'
    + '</div>',
  HTML_SPINNER_CT: '<span class="fw-spinner-container"> <span class="spinner-border spinner-border-sm" role="status" aria-hidden="true"></span></span',
  HTML_SPINNER_SM: '<span class="spinner-border spinner-border-sm me-2" role="status" aria-hidden="true"></span>',
  ICON_SORT_ASC: '<svg width="1em" height="1em" viewBox="0 0 16 16" class="bi bi-arrow-down" fill="currentColor" xmlns="http://www.w3.org/2000/svg"><path fill-rule="evenodd" d="M8 1a.5.5 0 0 1 .5.5v11.793l3.146-3.147a.5.5 0 0 1 .708.708l-4 4a.5.5 0 0 1-.708 0l-4-4a.5.5 0 0 1 .708-.708L7.5 13.293V1.5A.5.5 0 0 1 8 1z"/></svg>',
  ICON_SORT_DESC: '<svg width="1em" height="1em" viewBox="0 0 16 16" class="bi bi-arrow-up" fill="currentColor" xmlns="http://www.w3.org/2000/svg"><path fill-rule="evenodd" d="M8 15a.5.5 0 0 0 .5-.5V2.707l3.146 3.147a.5.5 0 0 0 .708-.708l-4-4a.5.5 0 0 0-.708 0l-4 4a.5.5 0 1 0 .708.708L7.5 2.707V14.5a.5.5 0 0 0 .5.5z"/></svg>',
  PWD_PROGRESS_BAR: '<div class="progress mt-1"><div class="progress-bar" role="progressbar" style="width: 0%" aria-valuenow="0" aria-valuemin="0" aria-valuemax="100"></div></div>',
  // messages
  MSG_UNSAVED_CHANGES: 'There are unsaved changes.\nDo you really want to Cancel editing the Form?',
  MSG_UNSAVED_CHANGES_CONFIRM: '<strong>There are unsaved changes.</strong><br>Do you really want to Cancel editing the Form?',
  MSG_AUTOSAVE_ERROR: 'Auto-save error. Server error occurred. Try again later.',
  MSG_UPLOAD_FAILED: 'Upload failed',
  MSG_DELETE_CONFIRM: 'Delete this record?',

  _componentRegistry: {},
  _scriptPromises: {},
  _stylePromises: {},

  scopeFromScript: function (scriptEl) {
    var $script = $(scriptEl || document.currentScript);
    if (!$script.length) return document;

    var $scope = $script.closest('[data-fw-component-scope]');
    if (!$scope.length) {
      $scope = $script.closest('.modal, .offcanvas, .dropdown-menu, .fw-component-scope');
    }

    return $scope.length ? $scope[0] : document;
  },

  // Find the element that triggered a modal by tracking data-fw-modal-trigger-id
  // scope: element inside modal or document; returns the trigger element or null if not found
  modalTriggerEl: function (scope) {
    var $scope = $(scope || document);
    var $modal = $scope.closest('.modal');
    if (!$modal.length) return null;

    var triggerId = $modal.data('fw-modal-trigger-id');
    if (!triggerId) return null;

    return document.querySelector('[data-fw-modal-trigger-id="' + triggerId + '"]');
  },

  loadScript: function (id, url) {
    if (!url) return Promise.resolve();
    var key = id || url;
    if (fw._scriptPromises[key]) return fw._scriptPromises[key];

    var existing = document.querySelector('script[data-fw-id="' + key + '"], script[src="' + url + '"]');
    if (existing) {
      fw._scriptPromises[key] = Promise.resolve();
      return fw._scriptPromises[key];
    }

    fw._scriptPromises[key] = new Promise(function (resolve, reject) {
      var script = document.createElement('script');
      script.src = url;
      script.async = false;
      script.dataset.fwId = key;
      script.onload = function () { resolve(); };
      script.onerror = function () { reject(new Error('Failed to load script: ' + url)); };
      document.head.appendChild(script);
    });

    return fw._scriptPromises[key];
  },

  loadStyle: function (id, url) {
    if (!url) return Promise.resolve();
    var key = id || url;
    if (fw._stylePromises[key]) return fw._stylePromises[key];

    var existing = document.querySelector('link[data-fw-id="' + key + '"], link[rel="stylesheet"][href="' + url + '"]');
    if (existing) {
      fw._stylePromises[key] = Promise.resolve();
      return fw._stylePromises[key];
    }

    fw._stylePromises[key] = new Promise(function (resolve, reject) {
      var link = document.createElement('link');
      link.rel = 'stylesheet';
      link.href = url;
      link.dataset.fwId = key;
      link.onload = function () { resolve(); };
      link.onerror = function () { reject(new Error('Failed to load stylesheet: ' + url)); };
      document.head.appendChild(link);
    });

    return fw._stylePromises[key];
  },

  registerComponent: function (name, config) {
    fw._componentRegistry[name] = config;
  },

  initComponent: function (name, options) {
    var opts = options || {};
    var component = opts.component || fw._componentRegistry[name] || {};

    var scope = opts.scope || document;
    var params = opts.params || {};
    var init = opts.init || component.init;
    var assetsUrls = opts.assetsUrls || component.assetsUrls || [];
    var scripts = typeof component.scripts === 'function' ? component.scripts(params) : (component.scripts || []);
    var styles = typeof component.styles === 'function' ? component.styles(params) : (component.styles || []);

    var scriptChain = Promise.resolve();
    var stylePromises = [];

    assetsUrls.forEach(function (url, index) {
      if (!url) return;
      var cleanUrl = url.split('?')[0].split('#')[0];
      if (cleanUrl.endsWith('.css')) {
        stylePromises.push(fw.loadStyle(name + ':asset-style:' + index, url));
      } else {
        scriptChain = scriptChain.then(function () {
          return fw.loadScript(name + ':asset-script:' + index, url);
        });
      }
    });

    scripts.forEach(function (src, index) {
      scriptChain = scriptChain.then(function () {
        return fw.loadScript(name + ':script:' + index, src);
      });
    });

    styles.forEach(function (href, index) {
      stylePromises.push(fw.loadStyle(name + ':style:' + index, href));
    });

    return Promise.all([scriptChain, Promise.all(stylePromises)])
      .then(function () {
        if (init) {
          init(scope, params);
        }
      })
      .catch(function (err) {
        console.error(err);
      });
  },

  initAutocompleteInputs: function (scope) {
    var root = scope || document;
    if (!root.querySelector('input[data-autocomplete]')) return Promise.resolve();

    var fwScript = document.querySelector('script[src*="/js/fw.js"]');
    var assetsUrl = fwScript ? fwScript.getAttribute('src').split('/js/fw.js')[0] : '/assets';
    return fw.initComponent('autocomplete', {
      scope: root,
      assetsUrls: [
        assetsUrl + '/lib/bootstrap-simple-autocomplete/bootstrap-simple-autocomplete.js'
      ],
      init: function (initScope) {
        if (typeof BootstrapSimpleAutocomplete !== 'function') return;

        $(initScope).find('input[data-autocomplete]').addBack('input[data-autocomplete]').each(function () {
          if (!this.isConnected || this.dataset.autocompleteInitialized) return;
          var isInitialized = this.parentElement
            && this.parentElement.classList.contains('position-relative')
            && this.nextElementSibling
            && this.nextElementSibling.classList.contains('dropdown-menu');
          if (isInitialized) {
            this.dataset.autocompleteInitialized = '1';
            return;
          }
          $(this).data('fw-autocomplete', new BootstrapSimpleAutocomplete(this));
          this.dataset.autocompleteInitialized = '1';
        });
      }
    });
  },

  // Dispose scoped component instances and plugin DOM before replacing/removing a scope.
  disposeComponents: function (scope) {
    var root = scope || document;
    if (!root) return;

    function safely(fn) {
      try {
        fn();
      } catch (err) {
        console.error(err);
      }
    }

    if (typeof root.dispatchEvent === 'function' && typeof CustomEvent === 'function') {
      root.dispatchEvent(new CustomEvent('fw-dispose', {
        bubbles: true,
        detail: {
          scope: root
        }
      }));
    }

    Object.keys(fw._componentRegistry || {}).forEach(function (name) {
      var component = fw._componentRegistry[name];
      if (!component || typeof component.dispose !== 'function') return;

      safely(function () {
        component.dispose(root);
      });
    });

    if (!window.jQuery) return;

    var $all = $(root).find('*').addBack();

    $all.filter('input[data-autocomplete]').each(function () {
      var $input = $(this);
      var autocomplete = $input.data('fw-autocomplete');
      if (!autocomplete) return;

      safely(function () {
        if (typeof autocomplete.destroy === 'function') autocomplete.destroy();
      });
      $input.removeData('fw-autocomplete');
    });

    $all.each(function () {
      var $el = $(this);
      var datepicker = $el.data('datepicker');
      if (!datepicker) return;

      safely(function () {
        if (typeof datepicker.hide === 'function') datepicker.hide();
        if (datepicker.hide_mousedown) {
          $(document).off('mousedown', datepicker.hide_mousedown);
        }
        if (datepicker.place) {
          $(window).off('resize', datepicker.place);
        }
        if (datepicker.picker && typeof datepicker.picker.remove === 'function') {
          datepicker.picker.off();
          datepicker.picker.remove();
        }
      });

      $el.removeData('datepicker fw-calendar-inited');
    });

    [
      ['select', 'select2', function ($el) { return $el.data('select2'); }],
      ['select.selectpicker', 'selectpicker', function ($el) { return $el.data('selectpicker') || $el.parent('.bootstrap-select').length; }],
      ['.ui-sortable', 'sortable', function ($el) { return $el.data('ui-sortable') || $el.data('sortable'); }]
    ].forEach(function (item) {
      if (!$.fn[item[1]]) return;

      $all.filter(item[0]).each(function () {
        var $el = $(this);
        if (!item[2]($el)) return;
        safely(function () {
          $el[item[1]]('destroy');
        });
      });
    });
  },

  // Unified helper: updates saved/unsaved status and optional progress spinner
  // is_changed: true/false updates internal changed flag, pass undefined to keep previous value
  // is_progress: true - show spinner, false - hide spinner, undefined - keep previous spinner state
  set_form_saved_status: function ($form, is_changed, is_progress) {
    var $f = $($form);
    if (!$f.length) return;

    // update changed flag if explicitly passed
    if (typeof is_changed === 'boolean') {
      $f.data('is-changed', is_changed);
    }
    var changed = $f.data('is-changed') === true;

    // determine spinner state
    if (typeof is_progress === 'boolean') {
      $f.data('is-progress', is_progress);
    }
    var isProgress = $f.data('is-progress') === true;

    function statusHtml(changed, isProgress) {
      var cls = changed ? 'bg-danger' : 'bg-success';
      var txt = changed ? 'not saved' : 'saved';
      return (isProgress ? fw.HTML_SPINNER_SM : '') + ' <span class="badge ' + cls + '">' + txt + '</span>';
    }

    $f.find('.form-saved-status').html(statusHtml(changed, isProgress));

    // A page can have several autosave forms; saved means all of them are saved.
    if ($f.is('form[data-autosave]')) {
      var $forms = $('form[data-autosave]');
      changed = $forms.toArray().some(form => $(form).data('is-changed') === true);
      isProgress = $forms.toArray().some(form => $(form).data('is-progress') === true);
    }
    $('.form-saved-status-global').html(statusHtml(changed, isProgress));
  },

  // requires https://github.com/osalabs/bootstrap-toaster
  ok: function (str, options){
    options = $.extend({}, options);
    ToastSuccess(str, options);
  },

  error: function (str, options){
    options = $.extend({}, options);
    ToastDanger(str, options);
  },

  // requires https://github.com/osalabs/bootstrap-alert-confirm-prompt
  // usage: fw.alert('Process completed','Worker');
  alert: function (content, title){
    alert(content, {title: title});
  },

  /*
  fw.confirm('Are you sure?', 'optional title', function(){
    //proceed OK answer
  });
  */
  confirm: function (content, title_or_cb, callback, options = {}){
    options = { ...options };
    if ($.isFunction(title_or_cb)){
      callback=title_or_cb;
    }else{
      options.title=title_or_cb;
    }

    confirm(content, options).then(result => {if (result) callback();});
  },

  //toggle on element between mutliple classes in order
  toggleClasses($el, arr_classes){
    let cur_index = -1;

    for (let i = 0; i < arr_classes.length; i++) {
        if ($el.hasClass(arr_classes[i])) {
            cur_index = i;
            break;
        }
    }

    // Remove the current class
    if (cur_index !== -1) {
        $el.removeClass(arr_classes[cur_index]);
    }

    // Add the next class in the array or go back to the start if we're at the end
    let nextClassIndex = (cur_index + 1) % arr_classes.length;
    $el.addClass(arr_classes[nextClassIndex]);
  },

  //debounce helper
  debounce(func, wait_msecs) {
    let timeout;

    return function executedFunction(...args) {
      const later = () => {
          clearTimeout(timeout);
          func(...args);
      };

      clearTimeout(timeout);
      timeout = setTimeout(later, wait_msecs);
    };
  },

    update_att_empty_state: function (context) {
    var $context = $(context);
    if (!$context.length) return;
    
    $context.find('.fw-empty-state').each(function () {
      var $empty = $(this);
      var $scope = $empty.closest('.fw-att-block');
      if (!$scope.length) $scope = $empty.closest('.att-list').parent();
      if (!$scope.length) $scope = $empty.parent();

      var hasAtt = $scope.find('.att-list .att-item, .att-info').filter(':visible').not('.tpl').length > 0;

      $empty.toggle(!hasAtt);
    });
  },

  //called on document ready
  setup_handlers: function (){
    //list screen init
    fw.make_table_list(".list");
    $(window).on('pageshow', function () {
      // History navigation restores checked inputs after pageshow finishes.
      setTimeout(fw.update_list_multi_buttons, 0);
    });
    fw.initAutocompleteInputs(document);

    //list screen init
    var $ffilter = $('form[data-list-filter]:first');

    //advanced search filter
    var on_toggle_search = function (e) {
      var $fis = $ffilter.find('input[name="f[is_search]"]');
      var $el = $('table.list .search');
      if ($el.is(':visible')){
          $el.hide();
          $fis.val('');
      } else {
          $el.show();
          $fis.val('1');
          if (!$('table.list:first .fw-column-filter').length) {
            //show search tooltip
            ToastInfo("WORD to search for contains word<br>"+
              "!WORD to search for NOT contains word<br>"+
              "=WORD to search for equals word<br>"+
              "!=WORD to search for NOT equals word<br>"+
              "&lt;=N, &lt;N, &gt;=N, &gt;N - compare numbers",
              {header: 'Search hints', html: true, autohide: false});
          }
      }
    };
    $(document).on('click', '.on-toggle-search', on_toggle_search);
    //open search if there is something
    var is_search = $('table.list .search input').filter(function () {
      return this.value.length > 0;
    }).length>0;
    if (is_search){
      on_toggle_search();
    }

    //list table density switch
    var on_toggle_density = function (e) {
      const $this=$(this);
      let $tbl = $this.closest('table.list');
      if (!$tbl.length){
        $tbl = $('table.list').first();
      }
      if (!$tbl.length) return;
      const $wrapper = $tbl.closest('.table-list-wrapper');
      const classes = ['table-sm', 'table-dense', 'table-normal'];

      fw.toggleClasses($tbl, classes);
      if ($tbl.is('.table-dense')){
        $wrapper.addClass('table-dense');
      }else{
        $wrapper.removeClass('table-dense');
      }
      let density_class = classes.find(cls => $tbl.hasClass(cls)) || '';

      //ajax post to save user preference to current url/(SaveUserViews) or custom url
      const url = $this.data('url') || (window.location.pathname.replace(/\/$/, "") + "/(SaveUserViews)");
      const xssToken = $tbl.closest('form').find("input[name=XSS]").val() || $this.data('xss');
      $.ajax({
          url: url,
          type: 'POST',
          dataType: 'json',
          data: {
              density: density_class,
              XSS: xssToken
          },
          success: function (data) {
            //console.log(data);
          },
          error: function (e) {
            console.error("An error occurred while saving user preferences:", e.statusText);
          }
      });
    };
    $(document).on('click', '.on-toggle-density', on_toggle_density);

    $(document).on('click', '.on-print', function(e){
      e.preventDefault();
      window.print();
    });

    $(document).on('click', '.fw-fieldset-legend', function () {
      const $fieldset = $(this).closest('.fw-fieldset');
      if (!$fieldset.length) return;
      $fieldset.toggleClass('is-collapsed');
    });

    $(document).on('keydown', '.fw-fieldset-legend', function (e) {
      if (e.key !== 'Enter' && e.key !== ' ') return;
      e.preventDefault();
      $(this).trigger('click');
    });

    var format_filter_date = function (d, timeZone) {
      if (timeZone) {
        try {
          const parts = new Intl.DateTimeFormat('en', {
            timeZone, year: 'numeric', month: '2-digit', day: '2-digit'
          }).formatToParts(d);
          const { year, month, day } = Object.fromEntries(parts.map(part => [part.type, part.value]));
          return year + '-' + month + '-' + day;
        } catch {
          return d.toISOString().slice(0, 10);
        }
      }
      var month = String(d.getMonth() + 1).padStart(2, '0');
      var day = String(d.getDate()).padStart(2, '0');
      return d.getFullYear() + '-' + month + '-' + day;
    };

    var split_filter_values = function (value) {
      if (!value) return [];
      return value.split(',').map(function (v) { return v.trim(); }).filter(function (v) { return v.length > 0; });
    };

    var autocomplete_filter_values = function ($filter) {
      var $input = $filter.find('[data-column-filter-values-text]');
      var text = $input.val() || '';
      if (!text) return [];
      if ($input.data('column-filter-option') === text) return [text];

      // Keep the applied choices intact when the displayed text was not edited.
      try {
        var applied = JSON.parse($filter.find('[data-column-filter-json]').val() || 'null');
        if (Array.isArray(applied?.values) && applied.values.join(',') === text) {
          return applied.values;
        }
      } catch {
        // An older filter value can be plain text.
      }

      return split_filter_values(text);
    };

    var read_column_filter_payload = function ($filter) {
      var type = $filter.data('column-filter-type');
      var blankOp = $filter.find('[data-column-filter-blank]').val() || '';
      var payload = null;
      if (blankOp === 'blank' || blankOp === 'not_blank') {
        payload = { type: blankOp };
      } else if (type === 'text') {
        var op = $filter.find('[data-column-filter-op]').val() || 'contains';
        var value = $filter.find('[data-column-filter-value]').val() || '';
        if (op === 'blank' || op === 'not_blank') payload = { type: op };
        else if (value.length) payload = { type: 'text', op: op, value: value };
      } else if (type === 'date_range') {
        var from = $filter.find('[data-column-filter-from]').val() || '';
        var to = $filter.find('[data-column-filter-to]').val() || '';
        if (from || to) payload = { type: 'date_range', from: from, to: to };
      } else if (type === 'multi_select' || type === 'autocomplete') {
        var values = $filter.find('[data-column-filter-values]').val();
        if (!values) {
          values = type === 'autocomplete'
            ? autocomplete_filter_values($filter)
            : split_filter_values($filter.find('[data-column-filter-values-text]').val() || '');
        }
        if (values.length) payload = { type: type, values: values };
      } else if (type === 'number_conditions') {
        payload = { type: 'number_conditions' };
        ['equal', 'gte', 'lte'].forEach(function (key) {
          var value = $filter.find('[data-column-filter-' + key + ']').val() || '';
          if (value.length) payload[key] = value;
        });
        var notEqual = $filter.find('[data-column-filter-not-equal]').val() || '';
        if (notEqual.length) payload.not_equal = notEqual;
        var from = $filter.find('[data-column-filter-from]').val() || '';
        var to = $filter.find('[data-column-filter-to]').val() || '';
        if (from.length && to.length) {
          payload.from = from;
          payload.to = to;
        }
        var nbFrom = $filter.find('[data-column-filter-not-between-from]').val() || '';
        var nbTo = $filter.find('[data-column-filter-not-between-to]').val() || '';
        if (nbFrom.length && nbTo.length) {
          payload.not_between_from = nbFrom;
          payload.not_between_to = nbTo;
        }
        if (Object.keys(payload).length === 1) payload = null;
      } else if (type === 'boolean') {
        var boolValue = $filter.find('[data-column-filter-value]').val() || '';
        if (boolValue === 'blank' || boolValue === 'not_blank') payload = { type: boolValue };
        else if (boolValue.length) payload = { type: 'boolean', value: boolValue };
      }

      return payload;
    };

    var update_column_filter_value = function ($filter) {
      var $target = $filter.find('[data-column-filter-json]');
      if (!$target.length) return;

      var payload = read_column_filter_payload($filter);
      $target.val(payload ? JSON.stringify(payload) : '');
    };

    $(document).on('autocomplete', '[data-column-filter-values-text]', function (e) {
      var option = e.originalEvent?.detail?.value;
      if (typeof option === 'string') {
        $(this).data('column-filter-option', option);
      }
    });

    $(document).on('input', '[data-column-filter-values-text]', function () {
      $(this).removeData('column-filter-option');
    });

    $(document).on('change input', '.fw-column-filter :input', function () {
      var $filter = $(this).closest('.fw-column-filter');
      if ($filter.data('column-filter-type') === 'text') {
        update_column_filter_value($filter);
      }
    });

    $(document).on('change', '.fw-column-filter-op', function () {
      $(this).closest('.fw-column-filter').find('[data-column-filter-value]').trigger('focus');
    });

    $(document).on('click', '[data-column-filter-quick]', function () {
      var $filter = $(this).closest('.fw-column-filter');
      var quick = $(this).data('column-filter-quick');
      var today = format_filter_date(new Date(), $filter.attr('data-column-filter-quick-timezone'));
      var from = new Date(today + 'T00:00:00Z');
      if (quick === 'week') from.setUTCDate(from.getUTCDate() - 6);
      else if (quick === 30 || quick === '30') from.setUTCDate(from.getUTCDate() - 29);
      $filter.find('[data-column-filter-blank]').val('');
      $filter.find('[data-column-filter-from]').val(from.toISOString().slice(0, 10));
      $filter.find('[data-column-filter-to]').val(today);
    });

    $(document).on('click', '[data-column-filter-apply]', function (e) {
      e.preventDefault();
      var $filter = $(this).closest('.fw-column-filter');
      update_column_filter_value($filter);
      $ffilter.find('input[name="f[is_search]"]').val('1');
      $ffilter.trigger('submit');
    });

    $(document).on('click', '[data-column-filter-clear]', function (e) {
      e.preventDefault();
      var $filter = $(this).closest('.fw-column-filter');
      $filter.find('[data-column-filter-json]').val('');
      $filter.find('[data-column-filter-op]').val('');
      $filter.find('[data-column-filter-blank]').val('');
      $filter.find('[data-column-filter-value]').val('');
      $filter.find('[data-column-filter-from]').val('');
      $filter.find('[data-column-filter-to]').val('');
      $filter.find('[data-column-filter-values]').val([]);
      $filter.find('[data-column-filter-values-text]').val('').removeData('column-filter-option');
      $filter.find('[data-column-filter-equal]').val('');
      $filter.find('[data-column-filter-not-equal]').val('');
      $filter.find('[data-column-filter-gte]').val('');
      $filter.find('[data-column-filter-lte]').val('');
      $filter.find('[data-column-filter-not-between-from]').val('');
      $filter.find('[data-column-filter-not-between-to]').val('');
      $ffilter.find('input[name="f[is_search]"]').val('1');
      $ffilter.trigger('submit');
    });

    $('table.list').on('keypress','.search :input', function(e) {
      if (e.which == 13) {// on Enter press
          e.preventDefault();
          var $filter = $(this).closest('.fw-column-filter');
          if ($filter.length && $filter.data('column-filter-type') !== 'text') {
              return false;
          }
          //on explicit search - could reset pagenum to 0
          //$ffilter.find('input[name="f[pagenum]"]').val(0);
          $ffilter.trigger('submit');
          return false;
      }
    });

    $(document).on('keydown', 'form[data-list-filter] input[name="f[s]"]', function (e) {
      if (e.which == 13) {
        e.preventDefault();
        $(this.form).trigger('submit');
        return false;
      }
    });

    //on filter form submit - add advanced search fields into form
    $ffilter.on('submit', function (e) {
        var $f = $ffilter;
        var $fis = $f.find('input[name="f[is_search]"]');
        if ($fis.val()=='1'){
            //if search ON - add search fields to the form
            $f.find('.osafw-list-search').remove();
            $('table.list:first .fw-column-filter[data-column-filter-type="text"]').each(function () {
              update_column_filter_value($(this));
            });
            var html=[];
            $('table.list:first .search :input').each(function (i, el) {
              if (el.name && el.value>''){
                html.push('<input class="osafw-list-search" type="hidden" name="'+el.name.replace(/"/g,'&quot;')+'" value="'+el.value.replace(/"/g,'&quot;')+'">');
              }
            });
            $f.append(html.join(''));
        }
    });

    //autosubmit filter on change filter fields
    $(document).on('change', 'form[data-list-filter][data-autosubmit] [name^="f["]:input:visible:not([data-nosubmit])', function(){
        $(this.form).trigger('submit');
    });

    //pager click via form filter submit so all filters applied
    $(document).on('click', '.pagination .page-link[data-pagenum]', function (e){
      var $this = $(this);
      var pagenum = $this.data('pagenum');
      var $f = $this.data('filter') ? $($this.data('filter')) : $('form[data-list-filter]:first');
      if ($f){
        e.preventDefault();
        $('<input type="hidden" name="f[pagenum]">').val(pagenum).appendTo($f);
        $f.submit();
      }
    });

    //pagesize change
    $(document).on('change', '.on-pagesize-change', function (e){
      e.preventDefault();
      var $this = $(this);
      var $f = $this.data('filter') ? $($this.data('filter')) : $('form[data-list-filter]:first');
      if ($f){
        $f.find('input[name="f[pagesize]"]').val($this.val());
        $f.submit();
      }
    });

    //list check all/none handler
    $(document).on('click', '.on-list-chkall', function (e){
      var $cbs = $(".multicb", this.form).prop('checked', this.checked);
      if (this.checked){
        $cbs.closest("tr").addClass("selected");
      }else{
        $cbs.closest("tr").removeClass("selected");
      }
    });

    //make list multi buttons floating if at least one row checked
    $(document).on('click', '.on-list-chkall, .multicb', function (e) {
      e.stopPropagation();//prevent tr click handler
      var $this = $(this);
      fw.update_list_multi_buttons();
      if ($this.is(".multicb")){
        if (this.checked){
          $this.closest("tr").addClass("selected");
        }else{
          $this.closest("tr").removeClass("selected");
        }
      }
    });

    //click on row - select/unselect row
    $(document).on('click', 'table.list:not([data-row-selectable="false"]) > tbody > tr', function (e) {
      // Do not process on text selection
      if (window.getSelection().toString() !== '') return;

      const $this = $(this);
      const $target = $(e.target);

      // Check if the clicked element or any of its parents is an interactive element
      if ($target.closest('a, button, input, select, textarea').length) {
        return; // Do not process if an interactive element was clicked
      }

      $this.find('.multicb:first').click();
    });

    $(document).on('click', '.on-delete-list-row', function (e){
      e.preventDefault();
      fw.delete_btn(this);
    });

    $(document).on('click', '.on-delete-multi', function (e){
      var el=this;
      if (!el._is_confirmed){
        e.preventDefault();
        if (!$('.multicb:checked').length) return;//exit if no rows selected

        fw.confirm('Are you sure to delete multiple selected records?', function(){
          el._is_confirmed=true;
          $(el).click();//trigger again after confirmed
        }, undefined, fw.delete_confirm_options());
      }
    });


    //form screen init
    fw.setup_cancel_form_handlers();
    fw.setup_autosave_form_handlers();
    fw.process_form_errors();
    fw.setup_file_drop_area();
    fw.setup_att_files_upload();

    function submit_refresh_form($control, is_save) {
      var $f = $control.closest('form');
      if (!$f.length) return;
      if ($f.data('is-ajaxsubmit') === true) {
        // Wait for in-flight autosave so refresh flags do not leak into the ajax save.
        setTimeout(function () {
          submit_refresh_form($control, is_save);
        }, 500);
        return;
      }
      var $refresh = $f.find('input[name=refresh]');
      var $refreshSave = $f.find('input[name=refresh_save]');
      if (!$refresh.length) {
        $refresh = $('<input type="hidden" name="refresh">').appendTo($f);
      }
      $refresh.val($control.attr('id') || $control.attr('name') || 1);
      if (is_save) {
        if (!$refreshSave.length) {
          $refreshSave = $('<input type="hidden" name="refresh_save">').appendTo($f);
        }
        $refreshSave.val(1);
      } else {
        $refreshSave.val('');
      }
      $f.submit();
    }

    $(document).on('change', '.on-refresh', function (e) {
      submit_refresh_form($(this), false);
    });

    $(document).on('change', '.on-refresh-save', function (e) {
      submit_refresh_form($(this), true);
    });

    $(document).on('keyup', '.on-multi-search', function (e) {
      var $this = $(this);
      var s = $this.val().toUpperCase();
      var $div = $this.closest('.field-multi-value');
      var $cb = $div.find('[data-s]');
      if (s>''){
          $cb.hide();
          $cb.filter(function () {
            return this.getAttribute('data-s').includes(s);
          }).show();
      }else{
          $cb.show();
      }
    });

    //on click - submit via POST with a spinner on clicked element
    //  with optional confirmation (if title set)
    //  optionally via ajax
    //  optionally replace target content (otherwise fw.ok(json.message) displayed)
    //  optionally show spinner
    //ex: <button type="button" class="btn btn-default on-fw-submit" data-url="SUBMIT_URL?XSS=<~SESSION[XSS]>" data-title="CONFIRMATION TITLE" data-ajax data-target="#optional" data-spinner>Button</button>
    $(document).on('click', '.on-fw-submit', function (e){
      e.preventDefault();
      var $this = $(this);
      var url = $this.data('url');
      var title = $this.data('title');
      var ajax = $this.is('[data-ajax]');
      var target = $this.data('target');
      var spinner = $this.is('[data-spinner]');

      if (title) {
        fw.confirm(title, function() {
          fw.submit($this, url, ajax, target, spinner);
        });
      } else {
        fw.submit($this, url, ajax, target, spinner);
      }
    });

    fw.textarea_autoresize('textarea.autoresize');
  },

  //submit url via POST form
  submit: function ($el, url, is_ajax, target, is_spinner) {
    var $form = $('<form action="' + url + '" method="post"></form>');

    if (is_spinner){
      var spinner = $(fw.HTML_SPINNER_CT);
      $el.prop('disabled', true).append(spinner); // Add spinner and disable button
    }

    var complete = function() {
      if (is_spinner){
        $el.prop('disabled', false).find('.fw-spinner-container').remove(); // Remove spinner and enable button
      }
    };

    if (is_ajax) {
      var options = {
        complete: complete // Ensure spinner is removed after the request completes
      };

      if (target) {
        options.target = target;
      } else {
        options.dataType = 'json';
        options.success = function(response) {
          fw.ok(response.message ?? 'Success'); // Display message using fw.ok
        };
        options.error = function(xhr, status, error) {
          fw.error("An error occurred: " + error); // Error handling
        };
      }

      $form.ajaxSubmit(options);
    } else {
      $form.appendTo('body').submit();//non-ajax submit
    }
  },

  //automatically resize textarea element to it's content (but no downsize smaller than initial)
  textarea_autoresize: function(selector){
    const textareas = document.querySelectorAll(selector);

    textareas.forEach(textarea => {
        const initialHeight = textarea.scrollHeight;

        function resizeTextarea() {
            // Reset textarea height to initial height to recalculate scroll height correctly
            textarea.style.height = `${initialHeight}px`;

            // Set the height to the scroll height, ensuring it doesn't go below initial height
            const newHeight = Math.max(initialHeight, textarea.scrollHeight);
            textarea.style.height = `${newHeight}px`;
        }

        textarea.addEventListener('input', resizeTextarea);
        resizeTextarea(); // Initialize the correct height
    });
  },

  //for all forms with data-check-changes on a page - setup changes tracker, call in $(document).ready()
  // <form data-check-changes>
  setup_cancel_form_handlers: function() {
    //on submit buttons handler
    // <button type="button" data-target="#form|modal" class="on-submit" [data-delay="300"] [data-refresh] [name="route_return" value="New"]>Submit</button>
    $(document).on('click', '.on-submit', function (e) {
      e.preventDefault();
      var $this=$(this);
      var target = $this.data('target');
      if (target == 'modal') target = $this.closest('.modal').find('form').first();
      var $form = target ? $(target) : $(this.form);

      //if has data-refresh - set refresh
      if ($this.data().hasOwnProperty('refresh')){
        $form.find('input[name=refresh]').val(1);
      }

      var bname = $this.attr('name');
      var bvalue = $this.attr('value');

      var submit_form = function() {
        var form = $form[0];
        if (!form) return;
        if (typeof form.reportValidity === 'function') {
          if (!form.reportValidity()) return;
        } else if (typeof form.checkValidity === 'function' && !form.checkValidity()) {
          return;
        }
        // Attach the clicked button's value only after browser validation passes.
        if (bname > '') {
          var $input = $form.find('input[name="' + bname + '"]');
          if (!$input.length) {
            $input = $('<input type="hidden" name="' + bname + '">').appendTo($form);
          }
          $input.val(bvalue);
        }
        $form.submit();
      };

      //if button has data-delay - submit with delay (in milliseconds)
      var delay = $this.data('delay');
      if (delay) {
         setTimeout(function () {
             submit_form();
         }, delay);
        }
      else {
        submit_form();
      }
    });

    //on cancel buttons handler
    // <a href="url" class="on-cancel">Cancel</a>
    // // <button type="button" data-href="url" class="on-cancel">Cancel</button>
    $(document).on('click', '.on-cancel', function (e) {
      e.preventDefault();
      var $this=$(this);
      var target = $this.data('target');
      var $form = (target) ? $(target) : $(this.form);
      var url = $this.prop('href');
      if (!url) url = $this.data('href');
      fw.cancel_form($form, url);
    });

    var $forms=$('form[data-check-changes]');
    if (!$forms.length) return; //skip if no forms found

    $(document.body).on('change', 'form[data-check-changes]', function(e, control){
      if (fw.is_form_data_change(control || e.target)) {
        $(this).data('is-changed', true);
      }
    });
    $(document.body).on('submit', 'form[data-check-changes]', function(){
      //on form submit - disable check for
      $(this).data('is-changed-submit', true);
    });
    $(window).on('beforeunload', function (e) {
      var is_changed = false;
      $forms.each(function(index, el) {
          var $form = $(el);
          if ( $form.data('is-changed')===true ){
              if ( $form.data('is-changed-submit')===true ) {
                  //it's a form submit - no need to check this form changes. Only if changes occurs on other forms, we'll ask
              }else{
                  is_changed=true;
                  return false;
              }
          }
      });
      if (is_changed){
          return fw.MSG_UNSAVED_CHANGES;
      }
    });
  },

  // Form-target changes are emitted by enhanced selects; search widgets are view-only.
  is_form_data_change: function (target) {
    var $control = $(target);
    return $control.is('form') || ($control.is(':input[name]')
      && !$control.is('.on-multi-search,.select2-search__field')
      && !$control.closest('.bs-searchbox,.select2-search').length);
  },

  //check if form changed
  // if yes - confirm before going to other url
  // if no - go to url
  cancel_form: function(f, url){
    var $f=$(f);

    if ($f.data('is-ajaxsubmit')===true || $f[0]?._to_autosave){
      // Blur queues a save before its request starts. Wait for both phases.
      setTimeout(function(){
        fw.cancel_form(f, url);
      },500);
      return false;
    }

    // No delayed idle save should run behind the leave confirmation.
    clearTimeout($f[0]?._to_autosave_idle);

    if ( $f.data('is-changed')===true ){
      fw.confirm(fw.MSG_UNSAVED_CHANGES_CONFIRM, function (){
        $f.data('is-changed', false);//force false so beforeunload will pass
        window.location=url;
      });
    }else{
      window.location=url;
    }
    return false;
  },

  //tries to auto save form via ajax on changes
  // '.form-saved-status' element updated with save status
  // <form data-autosave>
  setup_autosave_form_handlers: function () {
    var $asforms=$('form[data-autosave]');
    if (!$asforms.length) return; //skip if no autosave forms found

    //prevent submit if form is in ajax save
    $asforms.on('submit', function (e) {
      var $f = $(this);
      if ($f.data('is-ajaxsubmit')===true){
          //console.log('FORM SUBMIT CANCEL due to autosave in progress');
          e.preventDefault();
          return false;
      }
      $f.data('is-submitting',true); //tell autosave not to trigger
    });

    //when some input into the form happens - trigger autosave in 30s
    $(document.body).on('input', 'form[data-autosave]', function(e){
      if (!fw.is_form_data_change(e.target)) return;
      var $control = $(e.target);
      var $f = $(this);
      $f[0]._autosave_revision = ($f[0]._autosave_revision || 0) + 1;
      fw.set_form_saved_status($f, true);
      if ($control.is('[data-noautosave]')) {
        e.preventDefault();
        return;
      }

      $f[0]._autosave_eligible_revision = ($f[0]._autosave_eligible_revision || 0) + 1;

      // Restart only this form's idle timer.
      clearTimeout($f[0]._to_autosave_idle);
      $f[0]._to_autosave_idle = setTimeout(function(){
        //console.log('triggering autosave after 30s idle');
        trigger_autosave_if_changed($f);
      }, 30000);
    });

    //when change or blur happens - trigger autosave now(debounced)
    $(document.body).on('change', 'form[data-autosave]', function(e, control){
      var target = control || e.target;
      if (!fw.is_form_data_change(target)) return;
      var $f = $(this);
      $f[0]._autosave_revision = ($f[0]._autosave_revision || 0) + 1;
      fw.set_form_saved_status($f, true);
      if ($(target).is('[data-noautosave]')) {
        e.preventDefault();
        return;
      }
      $f[0]._autosave_eligible_revision = ($f[0]._autosave_eligible_revision || 0) + 1;
      //console.log('on form change', $f, e);
      $f.trigger('autosave');
    });
    // exclude search input in select controls
    $(document.body).on('blur', 'form[data-autosave] *:not(.bs-searchbox):not(.select2-search) > :input:not(button,[data-noautosave],.select2-search__field)', function(e){
      var $f = $(this.form);
      //console.log('on form input blur', $f);
      trigger_autosave_if_changed($f);
    });

    $(document.body).on('autosave', 'form[data-autosave]', function(e){
      //debounced autosave
      var $f = $(this);
      clearTimeout($f[0]._to_autosave);
      $f[0]._to_autosave = setTimeout(function(){
        $f[0]._to_autosave = null;
        form_autosave($f);
      }, 500);
    });

    function form_reset_state($f) {
      fw.set_form_saved_status($f, undefined, false); // hide spinner only
      $f.data('is-ajaxsubmit', false);
    }

    function form_handle_errors($f, data, hint_options, status){
        status = Number(status || data.error?.code);
        var issues = status > 400 && status !== 422 ? {} : data.form_issues ?? data.error?.details ?? {};
        fw.process_form_errors($f, issues);
        fw.error(data.error?.message || fw.MSG_AUTOSAVE_ERROR, hint_options);
    }

    function form_autosave($f) {
      if ($f.data('is-submitting')===true || $f.data('is-ajaxsubmit')===true){
          //console.log('on autosave - ALREADY SUBMITTING');
          //if form already submitting by user intput - schedule autosave again later
          $f.trigger('autosave');
          return false;
      }
      clearTimeout($f[0]._to_autosave_idle);
      var save_revision = $f[0]._autosave_revision || 0;
      var eligible_revision = $f[0]._autosave_eligible_revision || 0;
      $f[0]._autosave_submitted_revision = eligible_revision;
      $f.data('is-ajaxsubmit',true);
      var hint_options={};
      if ($f.data('autosave-sticky')){
        hint_options={sticky: true};
      }

      //console.log('before ajaxSubmit', $f);
      fw.set_form_saved_status($f, undefined, true); // show spinner
      $f.ajaxSubmit({
          dataType: 'json',
          success: function (data) {
              form_reset_state($f);
              //console.log('ajaxSubmit success', data);
              $('#fw-form-msg').hide();
              if (!data.error) {
                  $f[0]._autosave_saved_revision = eligible_revision;
                  // A response acknowledges only the edits included in that request.
                  var is_changed = save_revision !== ($f[0]._autosave_revision || 0);
                  fw.set_form_saved_status($f, is_changed);
                  fw.process_form_errors($f, data.form_issues ?? []);
                  if (data.is_new && data.location) {
                      window.location = data.location; //reload screen for new items
                  }
              }else{
                  form_handle_errors($f, data, hint_options);
              }
              if (data.msg) fw.ok(data.msg, hint_options);
              $f.trigger('autosave-success',[data]);
          },
          error: function (e) {
              form_reset_state($f);
              // console.log('ajaxSubmit error', e);
              let data = e.responseJSON??{};
              form_handle_errors($f, data, hint_options, e.status);
              $f.trigger('autosave-error',[e]);
          }
      });
    }

    function trigger_autosave_if_changed($f){
      var acknowledged_revision = $f.data('is-ajaxsubmit') === true
        ? $f[0]._autosave_submitted_revision : $f[0]._autosave_saved_revision;
      if (($f[0]._autosave_eligible_revision || 0) !== (acknowledged_revision || 0)){
          // Only autosave-eligible edits initiate a save; manual fields remain protected.
          $f.trigger('autosave');
      }
    }
  },

  // Clear feedback only in this form.
  clean_form_errors: function ($form) {
    $form=$($form);
    $form.find('.has-danger').removeClass('has-danger');
    $form.find('.is-invalid').removeClass('is-invalid');
    $form.find('[class^="err-"]').removeClass('invalid-feedback');
    $form.find('.fw-form-issue').remove();
  },

  //form - optional, if set - just this form processed
  // Accept a field/code map or structured issues, including in the existing data-errors attribute.
  process_form_errors: function (form, err_json) {
    $(form || 'form[data-errors]').each(function (i, el) {
      var $f = $(el);
      var errors = err_json ?? $f.data('errors');
      fw.clean_form_errors($f);
      var issues = Array.isArray(errors) ? errors : [];
      if ($.isPlainObject(errors)) {
        issues = Object.entries(errors).map(([field, code]) => ({ field, code, severity: 'error' }));
      }
      var error_fields = new Set(issues.filter(issue => issue && issue.severity !== 'warning').map(issue => issue.field));
      var $controls = $f.find(':input[name]');
      issues.forEach(function (issue) {
        if (!issue || !issue.field) return;
        var is_warning = issue.severity === 'warning';
        if (is_warning && error_fields.has(issue.field)) return;
        var $inputs = $controls.filter(function () {
          return this.name === issue.field || this.name === 'item[' + issue.field + ']';
        });
        if (!$inputs.length) return;
        var $anchor = $inputs.last();
        if ($anchor.parent().is('.input-group,.custom-control,.dropdown,.twitter-typeahead')) $anchor = $anchor.parent();
        if (!is_warning) {
          if (!$anchor.closest('form, table').is('table')) {
            $inputs.closest('.form-group,.form-row').not('.noerr').addClass('has-danger');
          }
          $inputs.addClass('is-invalid');
          $inputs.parent('.input-group,.dropdown,.twitter-typeahead').addClass('is-invalid');
        }
        var $codedFeedback = typeof issue.code === 'string' && issue.code.length
          ? $anchor.parent().find('.' + CSS.escape('err-' + issue.code)) : $();
        if (!is_warning && $codedFeedback.length) {
          // Preserve field-specific translations and application template customizations.
          $codedFeedback.addClass('invalid-feedback');
        } else if (typeof issue.message === 'string' && issue.message.length) {
          $('<div>', { class: 'fw-form-issue small ' + (is_warning ? 'text-warning' : 'invalid-feedback d-block') })
            .text(issue.message).insertAfter($anchor);
        }
      });
    });
  },

  /* structure:
    <div class="fw-file-drop-area">
        <span class="fake-btn">Choose files or drag and drop your files here</span>
        <input class="d-none" type="file" multiple >
    </div>
  */
  setup_file_drop_area: function (scope = document){
    scope.querySelectorAll('.fw-file-drop-area').forEach(dropArea => {
        const fileInput = dropArea.querySelector('input[type="file"]');
        const fakeBtn = dropArea.querySelector('.fake-btn');
        if (fileInput === null || fakeBtn === null) return;

        fakeBtn.onclick = () => fileInput.click();
        //fileInput.onchange = () => {
        //    fakeBtn.innerHTML = fileInput.files.length + ' file(s) selected';
        //};

        ['dragenter', 'dragover', 'dragleave', 'drop'].forEach(eventName => {
            dropArea.addEventListener(eventName, (e) => {
                e.preventDefault();
                e.stopPropagation();
                if (eventName === 'dragenter' || eventName === 'dragover') {
                    dropArea.classList.add('highlight');
                } else {
                    dropArea.classList.remove('highlight');
                }
            }, false);
        });

        dropArea.ondrop = (e) => {
            const files = e.dataTransfer.files;
            if (!fileInput.multiple && files.length > 1) {
                fw.error('Please drop one file at a time.');
                return;
            }

            fileInput.files = files;
            fileInput.dispatchEvent(new Event('change', { bubbles: true }))
        };
    });
  },

  setup_att_files_upload: function(){
    $(document).on('change', '.fw-file-drop-area input[type=file]', function(e){
      var $input = $(this);
      var $drop = $input.closest('.fw-file-drop-area');
      var files = Array.from(this.files || []); // making copy as array as below we clear input
      var $form = $drop.closest('form');
      if (!files.length) return;

      this.value = null; //cleanup files input

      var item_id = $drop.data('item-id');
      var upload_url = $drop.data('upload-url');
      var att_category = $drop.data('att-category') || ''; // optional
      var att_post_prefix = $drop.data('att-post-prefix') || ''; // should be set to related field name from config.json      
      var fwentity = $drop.data('fwentity') || '';
      if (!item_id) { 
          fw.alert('Save record first');
          $input.val('');
          return;
      }

      var $attBlock = $drop.closest('.fw-att-block');
      var $list = $attBlock.find('.att-list').first();
      if (!$list.length) $list = $drop.next('.att-list');
      files.forEach(function(file){
        var $item = $list.find('.tpl').clone().removeClass('tpl d-none');
        $item.find('.att-iname').text(file.name);
        $item.find('.att-size').text('('+fw.bytes2str(file.size)+')');
        var $progress = $item.find('.progress-bar');
        $list.append($item);
        fw.update_att_empty_state($attBlock.length ? $attBlock : $form);

        var fd = new FormData();
        fd.append('file1', file);
        fd.append('XSS', $input.closest('form').find('input[name=XSS]').val());
        if (att_category) fd.append('item[att_category]', att_category);
        if (fwentity) fd.append('item[fwentity]', fwentity);
        fd.append('item[item_id]', item_id);

        $.ajax({
          url: upload_url,
          type: 'POST',
          data: fd,
          processData: false,
          contentType: false,
          dataType: 'json',
          headers: { 'Accept': 'application/json' },

          xhr: function(){
            var xhr = new window.XMLHttpRequest();
            xhr.upload.addEventListener('progress', function(evt){
              if (evt.lengthComputable){
                var percent = evt.loaded / evt.total * 100;
                $progress.css('width', percent+'%');
              }
            }, false);
            return xhr;
          },
          success: function(res){
            $item.find('.progress').remove();
            if (res && !res.error){
              $item.find('.att-iname').attr("href", res.url).text(res.iname);
              $item.find('.att-post-prefix').attr("name", att_post_prefix + '[' + res.id + ']').val(1);
              //$drop.closest('form').trigger('autosave');
              if ($form.length){
                fw.set_form_saved_status($form, false);
              }
            }else{
              $item.remove();
              fw.error(res.error?.message || fw.MSG_UPLOAD_FAILED);
            }
            fw.update_att_empty_state($attBlock.length ? $attBlock : $form);
            $input.val('');
          },
          error: function(){
            $item.remove();
            fw.error(fw.MSG_UPLOAD_FAILED);
            fw.update_att_empty_state($attBlock.length ? $attBlock : $form);
            $input.val('');
          }
        });

      });
    });

    $(document).on('click', '.on-remove-att', function(){
      var $this = $(this);
      var $item=$this.closest('.att-item');
      var $form = $this.closest('form');
      var $attBlock = $this.closest('.fw-att-block');
      var $context = $attBlock.length ? $attBlock : $this.closest('.form-row, .form-group, form');
      if ($this.closest('.att-list').length){
        $item.remove(); //multi att - just remove
      }else{
        $item.hide().find(':input:hidden').val('');
      }      
      
      fw.update_att_empty_state($context.length ? $context : document);
      $form.trigger('autosave');
    });
  },

  // Preserve ordinary confirmation defaults; destructive actions opt in.
  delete_confirm_options: function () {
    return {
      buttons: [
        { text: 'Delete', class: 'btn-danger', value: true },
        { text: 'Cancel', class: 'btn-secondary', value: false }
      ],
      focus: 1
    };
  },

  delete_btn: function (ael){
    fw.confirm(fw.MSG_DELETE_CONFIRM, function(){
      $('#FOneDelete').attr('action', ael.href).submit();
    }, undefined, fw.delete_confirm_options());
    return false;
  },

  // Also called on initial render and history restoration, which may restore checked inputs.
  update_list_multi_buttons: function () {
    var $buttons = $('#list-btn-multi');
    var $form = $buttons.closest('form');
    var $rows = $form.length ? $form.find('.multicb') : $('.multicb');
    var count = $rows.filter(':checked').length;
    $buttons.toggleClass('position-sticky', count > 0);
    $buttons.find('.rows-num').text(count || '');
  },

  // if no data-filter defined, tries to find first form with data-list-filter
  // <table class="list" data-rowtitle="Double click to Edit" [data-rowtitle-type="explicit"] [data-filter="#FFilter"] [data-row-selectable="false"]>
  //  <thead>
  //    <tr data-sortby="" data-sortdir="asc|desc"
  //  ... <tr data-url="url to go on double click">
  //       <td data-rowtitle="override title on particular cell if 'explicit' set above">
  make_table_list: function(tbl){
    var $tbl=$(tbl);
    if (!$tbl.length) return; //skip if no list tables found
    fw.update_list_multi_buttons();

    var $f = $tbl.data('filter') ? $($tbl.data('filter')) : $('form[data-list-filter]:first');
    var is_selectable = !$tbl.is('[data-row-selectable="false"]');
    
    $tbl.on('dblclick', 'tbody tr', function(e){
      var $target = $(e.target);
      // Do not process on text selection, but only if clicked on the element with a selected text (double click on th/td padding selects all text inside the cell)
      if (window.getSelection().toString() !== '' && !$target.is('th, td')) return;

      if ($target.is('input.multicb')) return;
      var url=$(this).data('url');
      if (url) window.location=url;
    });

    var rowtitle=$tbl.data('rowtitle');
    if (typeof(rowtitle)=='undefined') rowtitle=(is_selectable ? 'Click to select, ' : '') + 'Double click to Edit';
    var title_selector = "tbody tr";
    if ($tbl.data('rowtitle-type')=='explicit') title_selector="tbody tr td.rowtitle";
    $tbl.find(title_selector).attr('title', rowtitle);

    var $sh=$tbl.find('tr[data-sortby]');
    var sortby=$sh.data('sortby');
    var sortdir=$sh.data('sortdir');

    var sort_img= (sortdir=='desc') ? fw.ICON_SORT_DESC : fw.ICON_SORT_ASC;
    var $th = $sh.find('th[data-sort="'+sortby+'"]').addClass('active-sort');
    var ariaSort = (sortdir == 'desc') ? 'descending' : 'ascending';
    $sh.find('th[data-sort]').removeAttr('aria-sort');
    $th.attr('aria-sort', ariaSort);
    var $thcont = !$tbl.is('.table-dense') && $th.find('div').length>0 ? $th.find('div') : $th;
    $thcont.append('<span class="ms-1">'+sort_img+'</span>');

    $sh.find('th[data-sort]').attr('tabindex', '0');
    $sh.on('keydown', 'th[data-sort]', function(e) {
      if (e.target === this && (e.key === 'Enter' || e.key === ' ')) {
        e.preventDefault();
        $(this).trigger('click');
      }
    });

    $sh.on('click', 'th[data-sort]', function() {
      var $td=$(this);
      var sortdir=$sh.data('sortdir');
      //console.log(sortdir, $td.is('.active'));

      if ( $td.is('.active-sort') ){
        //active column - change sort dir
        sortdir = (sortdir=='desc') ? 'asc' : 'desc';
      }else{
        //new collumn - set sortdir to default
        sortdir='asc';
      }

      $sh.find('th[data-sort]').removeAttr('aria-sort');
      $td.attr('aria-sort', (sortdir == 'desc') ? 'descending' : 'ascending');

      if (!$f) return; //skip if no filter form
      $('input[name="f[sortdir]"]', $f).val(sortdir);
      $('input[name="f[sortby]"]', $f).val( $td.data('sort') );

      $f.submit();
    });

    //make table header freeze if scrolled too far below
    $(window).on('resize, scroll', this.debounce(function() {
        fw.apply_scrollable_table($tbl);
      }, 10));
  },

  //make table in pane scrollable with fixed header
  //if scrollable header exists - just recalc positions (i.e. if called from window resize)
  //requires css  .data-header, .data-header table
  apply_scrollable_table: function ($table, is_force) {
      $table = $($table);
      if (!$table.length) return;//skip if no scrollable table defined

      var $scrollable = $table.closest('.scrollable');
      if (!$scrollable.length) {
          $table.wrap('<div class="scrollable">');
          $scrollable = $table.closest('.scrollable');
      }

      var $dh = $scrollable.find('.data-header');
      var to = $scrollable.offset();
      var win_scrollY= window.pageYOffset || document.documentElement.scrollTop;
      if (win_scrollY<to.top) {
          //no need to show fixed header
          $dh.remove();
          $table.find('thead').css({visibility: ''});
          return;
      }

      if (!$dh.length || is_force){
          $dh.remove();

          //create fixed header for the table
          var $th_orig = $table.find('thead:first');
          $th_orig.css({visibility: 'hidden'});

          var $th = $table.find('thead:first').clone(true);
          //$th.find('tr').not(':eq(0)').remove(); //leave just first tr
          $th.css({visibility: ''});

          var $htable = $('<table></table>').width($table.width()).append( $th );
          $htable[0].className = $table[0].className; //apply all classes
          $htable.removeClass('data-table');

          var $th0 = $table.find('thead:first > tr > th');
          var $thh = $htable.find('thead:first > tr > th');
          $th0.each(function(i,el) {
              $thh.eq(i).outerWidth( $(this).outerWidth() );
          });

          $dh = $('<div class="data-header"></div>').append($htable).css({
              top: 0,
              left: to.left-window.scrollX
          });

          $scrollable.append($dh);

      }else{
          //just adjust the header position
          $dh.css({
              left: to.left-window.scrollX
          });
      }
  },

  //optional, requires explicit call in onload.js
  // <a href="#" data-mail-name="NAME" data-mail-domain="DOM" data-mail="subject=XXX">[yyy]</a>
  setup_mailto: function (){
    $('a[data-mail-name]').each(function(index, el) {
      var $el = $(el);
      var name=$el.data('mail-name');
      if (name>''){
        var dom=$el.data('mail-domain');
        var more=$el.data('mail');

        el.href='mailto:'+name+'@'+dom+((more>'')?'?'+more:'');
        if ( $el.text()==='' ){
            $el.text(name+'@'+dom);
        }
      }else{
        $el.text('');
      }
    });
  },

  title2url: function (from_input, to_input){
      var title=$(from_input).val();
      title=title.toLowerCase();
      title=title.replace(/^\W+/,'');
      title=title.replace(/\W+$/,'');
      title=title.replace(/\W+/g,'-');
      $(to_input).val(title);
  },

  field_insert_at_cursor: function (myField, myValue) {
      //IE support
      if (document.selection) {
          myField.focus();
          sel = document.selection.createRange();
          sel.text = myValue;
      }
      //MOZILLA and others
      else if (myField.selectionStart || myField.selectionStart == '0') {
          var startPos = myField.selectionStart;
          var endPos = myField.selectionEnd;
          myField.value = myField.value.substring(0, startPos) + myValue + myField.value.substring(endPos, myField.value.length);
          myField.selectionStart = startPos + myValue.length;
          myField.selectionEnd = startPos + myValue.length;
      } else {
          myField.value += myValue;
      }
  },

  ajaxify_list_navigation: function (div_nav, onclick){
    $(div_nav).on('click', 'a', function(e){
      e.preventDefault();
      onclick(this);
    });
  },

  // password stength indicator
  // usage: $('#pwd').on('blur change keyup', fw.renderPwdBar);
  renderPwdBar: function(e) {
      var $this = $(this);
      var pwd = $this.val();
      var score = fw.scorePwd(fw.cleanPwd(pwd));
      var wbar = parseInt(score*100/120); //over 120 is max
      if (pwd.length>0 && wbar<10) wbar=10; //to show "bad"
      if (wbar>100) wbar=100;

      var $pr = $this.parent().find('.progress');
      if (!$pr.length){
          $pr = $(fw.PWD_PROGRESS_BAR).appendTo($this.parent());
      }
      var $bar = $pr.find('.progress-bar');
      $bar.css('width', wbar+'%');
      $bar.removeClass('bg-danger bg-warning bg-success bg-dark').addClass(fw.scorePwdClass(score))
      $bar.text(fw.scorePwdText(score))
      //console.log(pwd, score,'  ', wbar+'%');
  },

  // Match Users.cleanPwd: truncate before trimming .NET whitespace.
  cleanPwd: function(pwd) {
      return pwd.substring(0, 32).replace(/^[\u0009-\u000d\u0020\u0085\u00a0\u1680\u2000-\u200a\u2028\u2029\u202f\u205f\u3000]+|[\u0009-\u000d\u0020\u0085\u00a0\u1680\u2000-\u200a\u2028\u2029\u202f\u205f\u3000]+$/g, '');
  },

  scorePwd: function(pwd) {
      var result = 0;
      if (!pwd) return result;

      // award every unique letter until 5 repetitions
      var chars = {};
      for (var i=0; i<pwd.length; i++) {
          chars[pwd[i]] = (chars[pwd[i]] || 0) + 1;
          result += 5.0 / chars[pwd[i]];
      }

      // bonus points for mixing it up
      var vars = {
          digits: /\d/.test(pwd),
          lower: /[a-z]/.test(pwd),
          upper: /[A-Z]/.test(pwd),
          other: /\W/.test(pwd),
      }
      var ctr = 0;
      for (var k in vars) {
          ctr += (vars[k] == true) ? 1 : 0;
      }
      result += (ctr - 1) * 10;

      //adjust for length
      result = (Math.log(pwd.length) / Math.log(8))*result

      return result;
  },

  scorePwdClass: function(score) {
      if (score > 100) return "bg-dark";
      if (score > 60) return "bg-success";
      if (score >= 30) return "bg-warning";
      return "bg-danger";
  },

  scorePwdText: function(score) {
      if (score > 100) return "strong";
      if (score > 60) return "good";
      if (score >= 30) return "weak";
      return "bad";
  },

  bytes2str: function(bytes){
    var units=['B','KiB','MiB','GiB','TiB'];
    var i=0;
    while(bytes>=1024 && i<units.length-1){bytes/=1024;i++;}
    return Math.round(bytes*10)/10+' '+units[i];
  },

};
