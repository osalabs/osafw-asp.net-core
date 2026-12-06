var $modal = $('#modal-att');

$modal.off('click', '.thumbs a').on('click', '.thumbs a', function (e) {
    e.preventDefault();

    var $img = $(this).find('img');
    $modal.trigger('select.modal-att', [$(this).data('id'), $img.prop('alt'), $img.data('url'), $img.data('is_image') ] );

    $modal.modal('hide');
    return false;
});

//refresh if category changed
$modal.find('select[name="item[att_categories_id]"]').on('change', function(e){
    var url = $modal.data('load-url')+'?att_categories_id='+$(this).val();
    $modal.find('.modal-content').find('.thumbs').html(fw.HTML_LOADING).end().load( url );
});

$modal.find('input[type=file]').on('change', function(e){
    $modal.find('form').submit();
});

$modal.find('[data-bs-dismiss=modal]').on('click', function (e) {
    $modal.modal('hide');
});

$modal.find('form').ajaxForm({
    dataType : 'json',
    beforeSubmit: function(arr, $form, options) {
        if ( !$form.find("input[type=file]").val() ){
            fw.error("Please select file first!");
            return false;
        }

        $modal.find('.msg-button').hide();
        $modal.find('.msg-uploading').removeClass('d-none');
    },
    success  : function (data) {
        if (!data.error){
            $modal.trigger('select.modal-att', [data.id, data.iname, data.url, data.is_image ] );
            $modal.modal('hide');
        }else{
            fw.error(data.error?.message??'Server error');
        }
    },
    error: function (response) {
        fw.error(response.responseJSON?.error?.message ?? 'Server error');
    },
    complete: function () {
        $modal.find('.msg-button').show();
        $modal.find('.msg-uploading').addClass('d-none');
        $modal.find('input[type=file]').val('');
    }
});