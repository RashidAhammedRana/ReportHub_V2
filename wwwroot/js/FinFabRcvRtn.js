
$(document).ready(function () {

    "use strict";

    // =====================================
    // INITIALIZATION
    // =====================================

    let availableRollRequest = null;

    const $form = $("#receiveReturnForm");
    const $store = $("#StoreName");
    const $batch = $("#BatchNo");
    const $container = $("#availableRollsContainer");
    const $saveBtn = $("#saveBtn");

    const getRollsUrl = $form.attr("data-get-rolls-url");

    console.log("Fabric Return JS Loaded");
    console.log("Form Found:", $form.length);
    console.log("Available Container:", $container.length);
    console.log("GetRolls URL:", getRollsUrl);

    if (!$form.length || !$store.length || !$batch.length || !$container.length) {
        console.error("Required HTML elements are missing.");
        return;
    }

    // =====================================
    // SELECT2 INITIALIZATION
    // =====================================

    if ($.fn.select2 && !$batch.hasClass("select2-hidden-accessible")) {

        $batch.select2({
            placeholder: "-- Search or Select Batch No --",
            allowClear: true,
            width: "100%",
            minimumResultsForSearch: 0
        });

    }

    // =====================================
    // GET JSON PROPERTY
    // Supports camelCase and uppercase names
    // =====================================

    function getValue(item, property) {

        if (!item) return "";

        if (item[property] !== undefined) {
            return item[property];
        }

        const upperName = property.toUpperCase();

        if (item[upperName] !== undefined) {
            return item[upperName];
        }

        return "";
    }

    // =====================================
    // ESCAPE HTML
    // =====================================

    function escapeHtml(value) {

        return $("<div>")
            .text(value ?? "")
            .html();

    }

    // =====================================
    // CANCEL PREVIOUS REQUEST
    // =====================================

    function cancelPreviousRequest() {

        if (availableRollRequest) {

            availableRollRequest.abort();
            availableRollRequest = null;

        }

    }

    // =====================================
    // UPDATE SELECTED COUNT
    // =====================================

    function updateSelectedCount() {

        const total = $(".roll-checkbox").length;

        const selected = $(".roll-checkbox:checked").length;

        $("#selectedCount").text(
            "Selected: " + selected + " / " + total
        );

        $("#selectAllRolls").prop(
            "checked",
            total > 0 && total === selected
        );

        $("#selectAllRolls").prop(
            "indeterminate",
            selected > 0 && selected < total
        );

        $saveBtn.prop("disabled", selected === 0);

    }

    // =====================================
    // UPDATE HIDDEN BARCODE INPUTS
    // =====================================

    function updateSelectedBarcodes() {

        $(".barcode-hidden-input").remove();

        $(".roll-checkbox:checked").each(function () {

            const item = $(this).data("roll");

            const barcode = getValue(item, "barcode_no");

            if (barcode) {

                $("<input>", {
                    type: "hidden",
                    name: "BarcodeNos",
                    value: barcode,
                    class: "barcode-hidden-input"
                }).appendTo($form);

            }

        });

        updateSelectedCount();

        console.log(
            "Selected Barcodes:",
            $(".barcode-hidden-input").map(function () {
                return this.value;
            }).get()
        );

    }

    // =====================================
    // RESET ROLL CONTAINER
    // =====================================

    function resetRollContainer(message) {

        $container.html(`
            <div class="text-center text-muted p-3">
                ${escapeHtml(message)}
            </div>
        `);

        $(".barcode-hidden-input").remove();

        $("#selectedCount").text("Selected: 0 / 0");

        $saveBtn.prop("disabled", true);

        $("#selectAllRolls").prop({
            checked: false,
            indeterminate: false
        });

    }

    // =====================================
    // RENDER AVAILABLE ROLLS
    // =====================================

    function renderAvailableRolls(data) {

        console.log("Rendering Rolls:", data);

        if (!Array.isArray(data) || data.length === 0) {

            resetRollContainer("No available rolls found!");

            return;

        }

        // Build header and data container

        $container.html(`

            <div class="roll-header">

                <div>
                    <input type="checkbox"
                           id="selectAllRolls"
                           class="form-check-input"
                           title="Select All">
                </div>

                <div>Batch No</div>

                <div>Company Name</div>

                <div>Barcode No</div>

                <div>Available Qty</div>

                <div>Item Description</div>

            </div>

            <div id="rollDataContainer"></div>

        `);

        const $rollData = $("#rollDataContainer");

        // Render each roll

        $.each(data, function (index, item) {

            const batchNo = getValue(item, "batch_no");
            const company = getValue(item, "company_name");
            const barcode = getValue(item, "barcode_no");
            const quantity = getValue(item, "available_qnty");
            const description = getValue(item, "item_description");

            const row = $("<div>", {
                class: "roll-data"
            });

            // Checkbox

            const checkbox = $("<input>", {

                type: "checkbox",

                class: "form-check-input roll-checkbox",

                "aria-label": "Select barcode " + barcode

            });

            checkbox.data("roll", item);

            row.append(
                $("<div>").append(checkbox)
            );

            // Add readonly fields

            function addField(value, extraClass = "") {

                const field = $("<input>", {

                    type: "text",

                    class: "form-control form-control-sm " + extraClass,

                    readonly: true,

                    value: value ?? "",

                    title: value ?? ""

                });

                row.append(
                    $("<div>").append(field)
                );

            }

            addField(batchNo);

            addField(company);

            addField(barcode);

            addField(quantity);

            addField(description, "description-input");

            $rollData.append(row);

        });

        updateSelectedCount();

        console.log(
            "Rendered Rows:",
            $(".roll-data").length
        );

    }

    // =====================================
    // PROCESS AJAX RESPONSE
    // =====================================

    function processRollResponse(response, selectedStore) {

        console.log("Complete Response:", response);

        if (!response || !response.success) {

            resetRollContainer(
                response?.message || "Unable to load rolls."
            );

            Swal.fire({
                icon: "error",
                title: "Loading Failed!",
                text: response?.message || "Unable to load rolls."
            });

            return;

        }

        const totalRolls = response.totalRolls || 0;

        const returnedCount = response.returnedCount || 0;

        const availableCount = response.availableCount || 0;

        // =================================
        // ALL ROLLS ALREADY RETURNED
        // =================================

        if (response.allReturned) {

            resetRollContainer(
                "All rolls have already been returned."
            );

            Swal.fire({

                icon: "info",

                title: "All Rolls Returned!",

                html: `
                    <div class="text-center">

                        <h5>Batch No:
                            ${escapeHtml(response.batchNo)}
                        </h5>

                        <hr>

                        <h4 class="text-danger">
                            ${returnedCount} / ${totalRolls}
                        </h4>

                        <p>
                            All barcodes have already been returned.
                        </p>

                    </div>
                `,

                confirmButtonText: "OK"

            });

            return;

        }

        // =================================
        // SOME ROLLS ALREADY RETURNED
        // =================================

        if (returnedCount > 0) {

            Swal.fire({

                icon: "warning",

                title: "Previously Returned!",

                html: `
                    <div class="text-center">

                        <h5>Batch No:
                            ${escapeHtml(response.batchNo)}
                        </h5>

                        <hr>

                        <p>
                            Total Rolls:
                            <strong>${totalRolls}</strong>
                        </p>

                        <p class="text-danger">
                            Already Returned:
                            <strong>${returnedCount}</strong>
                        </p>

                        <p class="text-success">
                            Available Rolls:
                            <strong>${availableCount}</strong>
                        </p>

                        <hr>

                        <p>
                            Already returned barcodes
                            will not be displayed.
                        </p>

                    </div>
                `,

                confirmButtonText: "Continue"

            });

        }

        // =================================
        // AVAILABLE DATA VALIDATION
        // =================================

        if (!Array.isArray(response.data) || response.data.length === 0) {

            resetRollContainer("No available rolls found!");

            return;

        }

        // =================================
        // FILTER BY STORE
        // =================================

        const filteredData = response.data.filter(function (item) {

            const itemStore = getValue(item, "store_name");

            return String(itemStore)
                .trim()
                .toLowerCase() ===
                String(selectedStore)
                    .trim()
                    .toLowerCase();

        });

        console.log("Filtered Data:", filteredData);

        if (filteredData.length === 0) {

            resetRollContainer(
                "No available rolls found for selected Store!"
            );

            return;

        }

        // =================================
        // RENDER DATA
        // =================================

        renderAvailableRolls(filteredData);

    }

    // =====================================
    // STORE CHANGE
    // =====================================

    $store.on("change", function () {

        cancelPreviousRequest();

        $batch.val(null).trigger("change");

        resetRollContainer("Select Store and Batch No");

    });

    // =====================================
    // BATCH CHANGE
    // =====================================

    $batch.on("change", function () {

        const batchNo = $(this).val();

        const selectedStore = $store.val();

        console.log("Batch Changed:", batchNo);

        console.log("Selected Store:", selectedStore);

        console.log("Request URL:", getRollsUrl);

        cancelPreviousRequest();

        $(".barcode-hidden-input").remove();

        if (!batchNo || !selectedStore) {

            resetRollContainer(
                "Please select Store and Batch No"
            );

            return;

        }

        if (!getRollsUrl) {

            console.error("GetAvailableRolls URL is missing!");

            Swal.fire(
                "Error!",
                "GetAvailableRolls URL not configured.",
                "error"
            );

            return;

        }

        resetRollContainer("Loading available rolls...");

        availableRollRequest = $.ajax({

            url: getRollsUrl,

            type: "GET",

            dataType: "json",

            timeout: 130000,

            data: {
                batchNo: batchNo
            },

            // SUCCESS

            success: function (response) {

                processRollResponse(response, selectedStore);

            },

            // ERROR

            error: function (xhr, status, error) {

                if (status === "abort") return;

                console.error("AJAX Error:", {
                    status: status,
                    error: error,
                    response: xhr.responseText
                });

                resetRollContainer(
                    status === "timeout"
                        ? "Request timed out. Please try again."
                        : "Failed to load available rolls."
                );

                Swal.fire({

                    icon: "error",

                    title: "Loading Failed!",

                    text: status === "timeout"
                        ? "Request timed out. Please try again."
                        : "Failed to load available rolls."

                });

            },

            // COMPLETE

            complete: function () {

                availableRollRequest = null;

            }

        });

    });

    // =====================================
    // SELECT ALL
    // =====================================

    $(document).on("change", "#selectAllRolls", function () {

        const checked = $(this).is(":checked");

        $(".roll-checkbox").prop("checked", checked);

        updateSelectedBarcodes();

    });

    // =====================================
    // INDIVIDUAL CHECKBOX
    // =====================================

    $(document).on("change", ".roll-checkbox", function () {

        updateSelectedBarcodes();

    });

    // =====================================
    // FORM SUBMIT VALIDATION
    // =====================================

    $form.on("submit", function (e) {

        const store = $store.val();

        const batch = $batch.val();

        updateSelectedBarcodes();

        const barcodeCount = $(".barcode-hidden-input").length;

        if (!store) {

            e.preventDefault();

            alert("Please select Store Name.");

            return false;

        }

        if (!batch) {

            e.preventDefault();

            alert("Please select Batch No.");

            return false;

        }

        if (barcodeCount === 0) {

            e.preventDefault();

            alert("Please select at least one Barcode.");

            return false;

        }

        console.log(
            "Total Barcode Sending:",
            barcodeCount
        );

        $saveBtn
            .prop("disabled", true)
            .html('<i class="fa fa-spinner fa-spin"></i> Saving...');

        return true;

    });

    // =====================================
    // RESET BUTTON
    // =====================================

    $("#resetBtn").on("click", function () {

        cancelPreviousRequest();

        setTimeout(function () {

            $(".barcode-hidden-input").remove();

            $("#selectedCount").text("Selected: 0 / 0");

            $saveBtn
                .prop("disabled", true)
                .html('<i class="fa fa-save"></i> Save');

            resetRollContainer(
                "Select Store and Batch No"
            );

        }, 0);

    });

});
