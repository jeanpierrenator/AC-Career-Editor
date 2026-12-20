using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using AcCareerCore.Models;
using AcCareerCore.Services;
using AcCareerLauncher.Services;

namespace AcCareerLauncher.Views;

public partial class GraphicalCareerView : UserControl
{
    private enum GraphicalPage
    {
        Home,
        Garage,
        Dealership,
        Championships,
        History
    }

    private static readonly Brush CardNormalBg = new SolidColorBrush(Color.FromRgb(0x14, 0x1B, 0x26));
    private static readonly Brush CardSelectedBg = new SolidColorBrush(Color.FromRgb(0x1E, 0x29, 0x3B));
    private static readonly Brush CardNormalBorder = new SolidColorBrush(Color.FromRgb(0x28, 0x32, 0x44));
    private static readonly Brush CardSelectedBorder = new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6));
    private static readonly Brush RaceNextBorder = new SolidColorBrush(Color.FromRgb(0xE1, 0x1D, 0x48));

    private static readonly Brush EligibleBrush = new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99));
    private static readonly Brush IneligibleBrush = new SolidColorBrush(Color.FromRgb(0xFB, 0x71, 0x85));
    private static readonly Brush GoldBrush = new SolidColorBrush(Color.FromRgb(0xFB, 0xBF, 0x24));
    private static readonly Brush BlueBrush = new SolidColorBrush(Color.FromRgb(0x93, 0xC5, 0xFD));
    private static readonly Brush MutedBrush = new SolidColorBrush(Color.FromRgb(0x94, 0xA3, 0xB8));

    private IGraphicalCareerHost? _host;
    private GraphicalStateSnapshot? _state;
    private GraphicalPage _currentPage = GraphicalPage.Home;
    private bool _suppressEvents;

    private string? _selectedGarageCarId;
    private string _selectedBrand = "All Brands";
    private string? _selectedDealerCarId;
    private string? _selectedChampId;

    private List<GraphicalGarageCard> _garageCards = new();
    private List<GraphicalDealerCard> _allDealerCards = new();

    public GraphicalCareerView()
    {
        InitializeComponent();

        StandaloneStartPosCombo.Items.Add("P1 (Pole)");
        StandaloneStartPosCombo.Items.Add("Mid-Grid");
        StandaloneStartPosCombo.Items.Add("Back of Grid");
        StandaloneStartPosCombo.SelectedIndex = 2;
    }

    public void Initialize(IGraphicalCareerHost host)
    {
        _host = host;
    }

    public void RefreshState(GraphicalStateSnapshot state, string? selectCarId = null)
    {
        _state = state;
        if (!string.IsNullOrWhiteSpace(selectCarId))
        {
            _selectedGarageCarId = selectCarId;
        }

        RefreshHud();
        RefreshHomePage();
        RefreshGaragePage();
        RefreshDealershipPage();
        RefreshChampionshipsPage();
        RefreshHistoryPage();
    }

    private void NavigateTo(GraphicalPage page)
    {
        _currentPage = page;
        HomePage.Visibility = page == GraphicalPage.Home ? Visibility.Visible : Visibility.Collapsed;
        GaragePage.Visibility = page == GraphicalPage.Garage ? Visibility.Visible : Visibility.Collapsed;
        DealershipPage.Visibility = page == GraphicalPage.Dealership ? Visibility.Visible : Visibility.Collapsed;
        ChampionshipsPage.Visibility = page == GraphicalPage.Championships ? Visibility.Visible : Visibility.Collapsed;
        HistoryPage.Visibility = page == GraphicalPage.History ? Visibility.Visible : Visibility.Collapsed;
        BackToMenuButton.Visibility = page == GraphicalPage.Home ? Visibility.Collapsed : Visibility.Visible;
        AdversariesOverlay.Visibility = Visibility.Collapsed;
    }

    // ==================== TOP HUD ====================

    private void RefreshHud()
    {
        if (_state is null)
        {
            return;
        }

        var p = _state.Profile;
        if (!HudDriverNameBox.IsFocused)
        {
            HudDriverNameBox.Text = p.DriverName;
        }

        HudCreditsText.Text = $"{p.Credits:N0} Cr";
        HudGarageCountText.Text = $"🚗 {p.OwnedCars.Count}";
        HudRecordText.Text = $"🏆 {p.Wins}W / {p.RacesCompleted}R";

        if (_state.Package is { } pkg)
        {
            HudCareerNameText.Text = pkg.Manifest.Name;
            HudCareerSubText.Text = $"{pkg.Championships.Count} Championship(s) • {pkg.CarList.Cars.Count} Cars";
            HudStandaloneButton.Visibility = Visibility.Visible;
        }
        else
        {
            HudCareerNameText.Text = "Standalone Mode";
            HudCareerSubText.Text = "Free-form Career";
            HudStandaloneButton.Visibility = Visibility.Collapsed;
        }
    }

    private void BackToMenuButton_Click(object sender, RoutedEventArgs e) => NavigateTo(GraphicalPage.Home);
    private void DebugModeButton_Click(object sender, RoutedEventArgs e) => _host?.SwitchToDebugMode();
    private void AcFolderButton_Click(object sender, RoutedEventArgs e) => _host?.BrowseAcFolder();
    private void LoadPackButton_Click(object sender, RoutedEventArgs e) => _host?.BrowseCareerPack();
    private void StandaloneButton_Click(object sender, RoutedEventArgs e) => _host?.UnloadCareerPack();
    private void ResetCareerButton_Click(object sender, RoutedEventArgs e) => _host?.ResetCareer();

    private void HudDriverNameBox_LostFocus(object sender, RoutedEventArgs e)
    {
        _host?.UpdateDriverName(HudDriverNameBox.Text);
    }

    // ==================== HOME / MAIN MENU ====================

    private void RefreshHomePage()
    {
        if (_state is null)
        {
            return;
        }

        HomeAcWarningBanner.Visibility = _state.HasValidAcRoot ? Visibility.Collapsed : Visibility.Visible;

        if (_state.Package is { } pkg)
        {
            HomeHeroTitle.Text = pkg.Manifest.Name;
            HomeHeroDesc.Text = string.IsNullOrWhiteSpace(pkg.Manifest.Description)
                ? "Complete championships, earn credits, and win prize cars."
                : pkg.Manifest.Description;
            HomeQuickRaceBtn.Content = "🏁 Enter Championships";
            TileChampSubtitle.Text = $"{pkg.Championships.Count} championship(s) available • Compete for trophies & prize cars";
        }
        else
        {
            HomeHeroTitle.Text = "Assetto Corsa Career";
            HomeHeroDesc.Text = "Buy your first car in the Dealership, customize your livery, and race for credits.";
            HomeQuickRaceBtn.Content = "🏁 Launch Career Race";
            TileChampSubtitle.Text = "Standalone Career Race • Pick any installed track & weather";
        }

        var ownedCount = _state.Profile.OwnedCars.Count;
        TileGarageSubtitle.Text = ownedCount == 0
            ? "Empty garage — visit the Dealership to buy a car"
            : $"{ownedCount} car(s) in your garage • Inspect specs & change liveries";

        var dealerCount = _state.Package?.CarList.Cars.Count ?? _state.Catalog.Count;
        TileDealerSubtitle.Text = $"{dealerCount} car(s) across manufacturers • Balance: {_state.Profile.Credits:N0} Cr";
        TileHistorySubtitle.Text = $"{_state.Profile.RacesCompleted} Race(s) • {_state.Profile.Wins} Win(s) • {_state.Profile.TotalEarnings:N0} Cr earned";

        // Featured car in hero banner
        var featuredOwned = _state.Profile.OwnedCars.LastOrDefault();
        if (featuredOwned is not null)
        {
            var info = ResolveCarDisplay(featuredOwned.CarId);
            var previewPath = _state.ImageLoader.ResolveCarSkinPreviewPath(
                _state.AcRoot, featuredOwned.CarId, featuredOwned.PreferredSkinId, info.PreviewPath);
            HomeFeaturedCarImage.Source = _state.ImageLoader.LoadThumbnail(previewPath, 440);
            HomeFeaturedBrandImage.Source = _state.ImageLoader.LoadThumbnail(info.BadgePath, 64);
            HomeFeaturedCarEmptyText.Visibility = HomeFeaturedCarImage.Source is null ? Visibility.Visible : Visibility.Collapsed;
            HomeFeaturedLabel.Text = "FEATURED GARAGE CAR";
            HomeFeaturedCarName.Text = info.DisplayName;
        }
        else
        {
            HomeFeaturedCarImage.Source = null;
            HomeFeaturedBrandImage.Source = null;
            HomeFeaturedCarEmptyText.Visibility = Visibility.Visible;
            HomeFeaturedLabel.Text = "GARAGE EMPTY";
            HomeFeaturedCarName.Text = "Visit the Dealership to buy your first car";
        }
    }

    private void MenuChampionships_Click(object sender, RoutedEventArgs e) => NavigateTo(GraphicalPage.Championships);
    private void MenuChampionships_MouseUp(object sender, MouseButtonEventArgs e) => NavigateTo(GraphicalPage.Championships);
    private void MenuGarage_MouseUp(object sender, MouseButtonEventArgs e) => NavigateTo(GraphicalPage.Garage);
    private void MenuDealership_Click(object sender, RoutedEventArgs e) => NavigateTo(GraphicalPage.Dealership);
    private void MenuDealership_MouseUp(object sender, MouseButtonEventArgs e) => NavigateTo(GraphicalPage.Dealership);
    private void MenuHistory_MouseUp(object sender, MouseButtonEventArgs e) => NavigateTo(GraphicalPage.History);

    // ==================== GARAGE ====================

    private void RefreshGaragePage()
    {
        if (_state is null)
        {
            return;
        }

        var ownedCars = _state.Profile.OwnedCars;
        GarageHeaderCountText.Text = $"{ownedCars.Count} Car(s)";
        GarageEmptyBanner.Visibility = ownedCars.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        GarageScroll.Visibility = ownedCars.Count == 0 ? Visibility.Collapsed : Visibility.Visible;

        if (ownedCars.Count == 0)
        {
            _garageCards.Clear();
            GarageCardsControl.ItemsSource = null;
            GarageInspectorEmpty.Visibility = Visibility.Visible;
            GarageInspectorContent.Visibility = Visibility.Collapsed;
            return;
        }

        if (_selectedGarageCarId is null || !ownedCars.Any(c => string.Equals(c.CarId, _selectedGarageCarId, StringComparison.OrdinalIgnoreCase)))
        {
            _selectedGarageCarId = ownedCars[0].CarId;
        }

        var packCars = GetPackCarsById();
        var cards = new List<GraphicalGarageCard>(ownedCars.Count);
        foreach (var owned in ownedCars)
        {
            var info = ResolveCarDisplay(owned.CarId);
            packCars.TryGetValue(owned.CarId, out var packCar);
            var catalogPrice = packCar?.Price ?? info.Price;
            var sellValue = _state.CareerService.GetSellValue(owned, catalogPrice);

            var previewPath = _state.ImageLoader.ResolveCarSkinPreviewPath(
                _state.AcRoot, owned.CarId, owned.PreferredSkinId, info.PreviewPath);

            var isSelected = string.Equals(owned.CarId, _selectedGarageCarId, StringComparison.OrdinalIgnoreCase);

            cards.Add(new GraphicalGarageCard
            {
                Owned = owned,
                Installed = info.Installed,
                CarId = owned.CarId,
                DisplayName = info.DisplayName,
                Brand = string.IsNullOrWhiteSpace(info.Brand) ? "Unknown" : info.Brand,
                Country = info.Country,
                YearText = info.Year?.ToString() ?? "-",
                CarClass = info.CarClass.ToUpperInvariant(),
                Drivetrain = string.IsNullOrWhiteSpace(info.Drivetrain) ? "-" : info.Drivetrain,
                BhpText = info.BhpText,
                WeightText = info.WeightText,
                SellValue = sellValue,
                AvailableSkins = info.Installed?.AvailableSkins ?? Array.Empty<string>(),
                PreviewImage = _state.ImageLoader.LoadThumbnail(previewPath, 300),
                BrandBadgeImage = _state.ImageLoader.LoadThumbnail(info.BadgePath, 48),
                StatsLine = $"{owned.Races}R • {owned.Wins}W • Best {(owned.BestFinish.HasValue ? $"P{owned.BestFinish.Value}" : "-")}",
                CardBackground = isSelected ? CardSelectedBg : CardNormalBg,
                CardBorder = isSelected ? CardSelectedBorder : CardNormalBorder
            });
        }

        _garageCards = cards;
        GarageCardsControl.ItemsSource = cards;

        var selectedCard = cards.FirstOrDefault(c => string.Equals(c.CarId, _selectedGarageCarId, StringComparison.OrdinalIgnoreCase)) ?? cards[0];
        PopulateGarageInspector(selectedCard);
    }

    private void GarageCard_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GraphicalGarageCard card })
        {
            _selectedGarageCarId = card.CarId;
            RefreshGaragePage();
        }
    }

    private void PopulateGarageInspector(GraphicalGarageCard card)
    {
        if (_state is null)
        {
            return;
        }

        GarageInspectorEmpty.Visibility = Visibility.Collapsed;
        GarageInspectorContent.Visibility = Visibility.Visible;

        var info = ResolveCarDisplay(card.CarId);
        var previewPath = _state.ImageLoader.ResolveCarSkinPreviewPath(
            _state.AcRoot, card.CarId, card.Owned.PreferredSkinId, info.PreviewPath);

        GarageDetailImage.Source = _state.ImageLoader.LoadThumbnail(previewPath, 520);
        GarageDetailBrandLogo.Source = card.BrandBadgeImage;
        GarageDetailBrandText.Text = card.Brand.ToUpperInvariant();
        GarageDetailNameText.Text = card.DisplayName;

        GarageSpecBhp.Text = card.BhpText;
        GarageSpecWeight.Text = card.WeightText;
        GarageSpecClass.Text = $"{card.CarClass} / {card.Drivetrain}";
        GarageSpecYearCountry.Text = string.IsNullOrWhiteSpace(card.Country)
            ? card.YearText
            : $"{card.YearText} • {card.Country}";
        GarageSpecRecord.Text = $"{card.Owned.Races} Races / {card.Owned.Wins} Wins";
        GarageSpecBest.Text = card.Owned.BestFinish.HasValue ? $"P{card.Owned.BestFinish.Value}" : "-";
        GarageSpecOrigin.Text = card.Owned.AcquiredFrom;
        GarageSpecSellValue.Text = $"{card.SellValue:N0} Cr";

        _suppressEvents = true;
        try
        {
            GarageDetailSkinCombo.Items.Clear();
            foreach (var skin in card.AvailableSkins)
            {
                GarageDetailSkinCombo.Items.Add(skin);
            }

            GarageDetailSkinCombo.IsEnabled = card.AvailableSkins.Count > 0;
            if (card.AvailableSkins.Count > 0)
            {
                var idx = card.AvailableSkins.ToList().FindIndex(s =>
                    string.Equals(s, card.Owned.PreferredSkinId, StringComparison.OrdinalIgnoreCase));
                GarageDetailSkinCombo.SelectedIndex = idx >= 0 ? idx : 0;
            }
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void GarageDetailSkinCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || _selectedGarageCarId is null || GarageDetailSkinCombo.SelectedItem is not string skinId)
        {
            return;
        }

        _host?.SetPreferredSkin(_selectedGarageCarId, skinId);
    }

    private void GarageRaceWithCarBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedGarageCarId is not null)
        {
            SelectCarInRaceCombos(_selectedGarageCarId);
        }

        NavigateTo(GraphicalPage.Championships);
    }

    private void GarageSellCarBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedGarageCarId is null)
        {
            return;
        }

        _host?.SellCar(_selectedGarageCarId);
    }

    // ==================== DEALERSHIP (GROUPED BY BRAND + LITTLE LOGO) ====================

    private void RefreshDealershipPage()
    {
        if (_state is null)
        {
            return;
        }

        var list = new List<GraphicalDealerCard>();

        if (_state.Package is { } pkg)
        {
            foreach (var entry in pkg.CarList.Cars)
            {
                _state.CatalogById.TryGetValue(entry.CarId, out var installed);
                var isOwned = _state.CareerService.OwnsCar(entry.CarId);
                var displayName = !string.IsNullOrWhiteSpace(entry.DisplayName)
                    ? entry.DisplayName
                    : (installed?.DisplayName ?? entry.CarId);
                var brand = !string.IsNullOrWhiteSpace(entry.Brand) ? entry.Brand : (installed?.Brand ?? "Other");
                var carClass = !string.IsNullOrWhiteSpace(entry.CarClass) ? entry.CarClass : (installed?.CarClass ?? "-");
                var bhpText = entry.Bhp.HasValue ? $"{entry.Bhp.Value} bhp" : (installed?.BhpText ?? "-");
                var weightText = entry.WeightKg.HasValue ? $"{entry.WeightKg.Value} kg" : (installed?.WeightText ?? "-");
                var drivetrain = !string.IsNullOrWhiteSpace(entry.Drivetrain) ? entry.Drivetrain : (installed?.Drivetrain ?? "-");
                var yearText = (entry.Year ?? installed?.Year)?.ToString() ?? "-";
                var country = !string.IsNullOrWhiteSpace(entry.Country) ? entry.Country : (installed?.Country ?? string.Empty);

                string statusText;
                Brush statusColor;
                if (isOwned)
                {
                    statusText = "OWNED";
                    statusColor = EligibleBrush;
                }
                else if (installed is null)
                {
                    statusText = "NOT INSTALLED";
                    statusColor = IneligibleBrush;
                }
                else if (entry.Availability == CarAvailability.PrizeOnly)
                {
                    statusText = "PRIZE ONLY";
                    statusColor = GoldBrush;
                }
                else
                {
                    statusText = string.Empty;
                    statusColor = MutedBrush;
                }

                var priceDisplay = entry.Availability == CarAvailability.PrizeOnly
                    ? "Prize Car Only"
                    : entry.CanBuyNew && entry.CanBuyAftermarket
                        ? $"{entry.Price:N0} Cr (Used: {entry.EffectiveAftermarketPrice:N0})"
                        : entry.CanBuyNew
                            ? $"{entry.Price:N0} Cr"
                            : $"{entry.EffectiveAftermarketPrice:N0} Cr (Used)";

                list.Add(new GraphicalDealerCard
                {
                    CarId = entry.CarId,
                    CareerEntry = entry,
                    Installed = installed,
                    IsOwned = isOwned,
                    DisplayName = displayName,
                    Brand = string.IsNullOrWhiteSpace(brand) ? "Other" : brand,
                    CarClass = carClass,
                    BhpText = bhpText,
                    WeightText = weightText,
                    Drivetrain = string.IsNullOrWhiteSpace(drivetrain) ? "-" : drivetrain,
                    YearText = yearText,
                    Country = country,
                    Notes = entry.Notes,
                    PriceDisplay = priceDisplay,
                    StatusText = statusText,
                    StatusColor = statusColor,
                    StatusBadgeVisibility = string.IsNullOrEmpty(statusText) ? Visibility.Collapsed : Visibility.Visible,
                    PreviewImage = _state.ImageLoader.LoadThumbnail(installed?.PreviewImagePath, 300),
                    BrandBadgeImage = _state.ImageLoader.LoadThumbnail(installed?.BadgeImagePath, 48),
                    BadgePath = installed?.BadgeImagePath,
                    CardBackground = CardNormalBg,
                    CardBorder = CardNormalBorder
                });
            }
        }
        else
        {
            foreach (var car in _state.Catalog)
            {
                var isOwned = _state.CareerService.OwnsCar(car.CarId);
                list.Add(new GraphicalDealerCard
                {
                    CarId = car.CarId,
                    Installed = car,
                    IsOwned = isOwned,
                    DisplayName = car.DisplayName,
                    Brand = string.IsNullOrWhiteSpace(car.Brand) ? "Other" : car.Brand,
                    CarClass = car.CarClass,
                    BhpText = car.BhpText,
                    WeightText = car.WeightText,
                    Drivetrain = string.IsNullOrWhiteSpace(car.Drivetrain) ? "-" : car.Drivetrain,
                    YearText = car.Year?.ToString() ?? "-",
                    Country = car.Country,
                    Notes = string.Empty,
                    PriceDisplay = $"{car.Price:N0} Cr",
                    StatusText = isOwned ? "OWNED" : string.Empty,
                    StatusColor = isOwned ? EligibleBrush : MutedBrush,
                    StatusBadgeVisibility = isOwned ? Visibility.Visible : Visibility.Collapsed,
                    PreviewImage = _state.ImageLoader.LoadThumbnail(car.PreviewImagePath, 300),
                    BrandBadgeImage = _state.ImageLoader.LoadThumbnail(car.BadgeImagePath, 48),
                    BadgePath = car.BadgeImagePath,
                    CardBackground = CardNormalBg,
                    CardBorder = CardNormalBorder
                });
            }
        }

        _allDealerCards = list;
        PopulateDealershipBrands(list);
        ApplyDealershipFilters();
    }

    private void PopulateDealershipBrands(List<GraphicalDealerCard> allCards)
    {
        if (_state is null)
        {
            return;
        }

        var brandRows = new List<BrandListItem>
        {
            new("All Brands", allCards.Count, null)
        };

        var grouped = allCards
            .GroupBy(c => c.Brand, StringComparer.OrdinalIgnoreCase)
            .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase);

        foreach (var g in grouped)
        {
            var logoPath = g.Select(x => x.BadgePath).FirstOrDefault(p => !string.IsNullOrEmpty(p));
            var logo = _state.ImageLoader.LoadThumbnail(logoPath, 48);
            brandRows.Add(new BrandListItem(g.Key, g.Count(), logo));
        }

        _suppressEvents = true;
        try
        {
            DealershipBrandsList.ItemsSource = brandRows;
            var match = brandRows.FirstOrDefault(b => string.Equals(b.Name, _selectedBrand, StringComparison.OrdinalIgnoreCase));
            DealershipBrandsList.SelectedItem = match ?? brandRows[0];
            _selectedBrand = (DealershipBrandsList.SelectedItem as BrandListItem)?.Name ?? "All Brands";
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void ApplyDealershipFilters()
    {
        var query = DealershipSearchBox.Text.Trim();
        var filterIdx = DealershipFilterCombo.SelectedIndex;

        var filtered = _allDealerCards.Where(c =>
        {
            if (!string.Equals(_selectedBrand, "All Brands", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(c.Brand, _selectedBrand, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            if (filterIdx == 1) // Available to Buy
            {
                if (c.IsOwned || c.Installed is null) return false;
                if (c.CareerEntry is not null && c.CareerEntry.Availability == CarAvailability.PrizeOnly) return false;
            }
            else if (filterIdx == 2) // Aftermarket
            {
                if (c.CareerEntry is null || !c.CareerEntry.CanBuyAftermarket) return false;
            }
            else if (filterIdx == 3) // Owned
            {
                if (!c.IsOwned) return false;
            }

            if (!string.IsNullOrEmpty(query)
                && !c.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !c.Brand.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !c.CarClass.Contains(query, StringComparison.OrdinalIgnoreCase)
                && !c.CarId.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            return true;
        }).ToList();

        foreach (var card in filtered)
        {
            var isSelected = string.Equals(card.CarId, _selectedDealerCarId, StringComparison.OrdinalIgnoreCase);
            card.CardBackground = isSelected ? CardSelectedBg : CardNormalBg;
            card.CardBorder = isSelected ? CardSelectedBorder : CardNormalBorder;
        }

        DealershipCardsControl.ItemsSource = filtered;

        var selected = filtered.FirstOrDefault(c => string.Equals(c.CarId, _selectedDealerCarId, StringComparison.OrdinalIgnoreCase))
                       ?? filtered.FirstOrDefault();
        if (selected is not null)
        {
            _selectedDealerCarId = selected.CarId;
            selected.CardBackground = CardSelectedBg;
            selected.CardBorder = CardSelectedBorder;
            PopulateDealershipInspector(selected);
        }
        else
        {
            DealerInspectorEmpty.Visibility = Visibility.Visible;
            DealerInspectorContent.Visibility = Visibility.Collapsed;
        }
    }

    private void PopulateDealershipInspector(GraphicalDealerCard card)
    {
        if (_state is null)
        {
            return;
        }

        DealerInspectorEmpty.Visibility = Visibility.Collapsed;
        DealerInspectorContent.Visibility = Visibility.Visible;

        DealerDetailImage.Source = _state.ImageLoader.LoadThumbnail(card.Installed?.PreviewImagePath, 500);
        DealerDetailBrandLogo.Source = card.BrandBadgeImage;
        DealerDetailBrandText.Text = card.Brand.ToUpperInvariant();
        DealerDetailNameText.Text = card.DisplayName;

        DealerSpecBhp.Text = card.BhpText;
        DealerSpecWeight.Text = card.WeightText;
        DealerSpecClass.Text = $"{card.CarClass.ToUpperInvariant()} / {card.Drivetrain}";
        DealerSpecYearCountry.Text = string.IsNullOrWhiteSpace(card.Country)
            ? card.YearText
            : $"{card.YearText} • {card.Country}";
        DealerSpecNotes.Text = string.IsNullOrWhiteSpace(card.Notes) ? "-" : card.Notes;

        if (card.IsOwned)
        {
            DealerBuyNewBtn.IsEnabled = false;
            DealerBuyNewBtn.Content = "Already Owned";
            DealerBuyUsedBtn.Visibility = Visibility.Collapsed;
            DealerStatusMessage.Text = "This car is already in your garage.";
            return;
        }

        if (card.Installed is null)
        {
            DealerBuyNewBtn.IsEnabled = false;
            DealerBuyNewBtn.Content = "Not Installed";
            DealerBuyUsedBtn.Visibility = Visibility.Collapsed;
            DealerStatusMessage.Text = $"Car folder '{card.CarId}' was not found in Assetto Corsa.";
            return;
        }

        if (card.CareerEntry is { } entry)
        {
            if (entry.Availability == CarAvailability.PrizeOnly)
            {
                DealerBuyNewBtn.IsEnabled = false;
                DealerBuyNewBtn.Content = "Prize Car Only";
                DealerBuyUsedBtn.Visibility = Visibility.Collapsed;
                DealerStatusMessage.Text = "Win this car in a championship!";
                return;
            }

            if (entry.CanBuyNew)
            {
                DealerBuyNewBtn.Visibility = Visibility.Visible;
                DealerBuyNewBtn.Content = $"Buy New — {entry.Price:N0} Cr";
                DealerBuyNewBtn.IsEnabled = _state.Profile.Credits >= entry.Price;
            }
            else
            {
                DealerBuyNewBtn.Visibility = Visibility.Collapsed;
            }

            if (entry.CanBuyAftermarket)
            {
                DealerBuyUsedBtn.Visibility = Visibility.Visible;
                DealerBuyUsedBtn.Content = $"Buy Aftermarket — {entry.EffectiveAftermarketPrice:N0} Cr";
                DealerBuyUsedBtn.IsEnabled = _state.Profile.Credits >= entry.EffectiveAftermarketPrice;
            }
            else
            {
                DealerBuyUsedBtn.Visibility = Visibility.Collapsed;
            }

            DealerStatusMessage.Text = $"Your balance: {_state.Profile.Credits:N0} Cr";
        }
        else
        {
            DealerBuyUsedBtn.Visibility = Visibility.Collapsed;
            DealerBuyNewBtn.Visibility = Visibility.Visible;
            DealerBuyNewBtn.Content = $"Buy Car — {card.Installed.Price:N0} Cr";
            DealerBuyNewBtn.IsEnabled = _state.Profile.Credits >= card.Installed.Price;
            DealerStatusMessage.Text = _state.Profile.Credits >= card.Installed.Price
                ? $"Your balance: {_state.Profile.Credits:N0} Cr"
                : $"Need {card.Installed.Price - _state.Profile.Credits:N0} more Cr.";
        }
    }

    private void DealershipBrandsList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents || DealershipBrandsList.SelectedItem is not BrandListItem brand)
        {
            return;
        }

        _selectedBrand = brand.Name;
        ApplyDealershipFilters();
    }

    private void DealershipSearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (!_suppressEvents)
        {
            ApplyDealershipFilters();
        }
    }

    private void DealershipFilterCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_suppressEvents && IsLoaded)
        {
            ApplyDealershipFilters();
        }
    }

    private void DealershipCard_MouseUp(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GraphicalDealerCard card })
        {
            _selectedDealerCarId = card.CarId;
            ApplyDealershipFilters();
        }
    }

    private void DealerBuyNewBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedDealerCarId is not null)
        {
            _host?.BuyCar(_selectedDealerCarId, buyAftermarket: false);
        }
    }

    private void DealerBuyUsedBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_selectedDealerCarId is not null)
        {
            _host?.BuyCar(_selectedDealerCarId, buyAftermarket: true);
        }
    }

    // ==================== CHAMPIONSHIPS / CAREER RACE ====================

    private void RefreshChampionshipsPage()
    {
        if (_state is null)
        {
            return;
        }

        var hasPack = _state.Package is not null;
        PackChampRoot.Visibility = hasPack ? Visibility.Visible : Visibility.Collapsed;
        StandaloneChampRoot.Visibility = hasPack ? Visibility.Collapsed : Visibility.Visible;

        if (hasPack)
        {
            RefreshPackChampionships();
        }
        else
        {
            RefreshStandaloneRacePage();
        }
    }

    private void RefreshPackChampionships()
    {
        if (_state?.Package is not { } pkg)
        {
            return;
        }

        var champItems = pkg.Championships.Select(entry =>
        {
            _state.Profile.ChampionshipProgress.TryGetValue(entry.Definition.Id, out var prog);
            return new GraphicalChampItem(entry, prog);
        }).ToList();

        _suppressEvents = true;
        try
        {
            ChampListBox.ItemsSource = champItems;
            if (champItems.Count > 0)
            {
                var match = _selectedChampId is not null
                    ? champItems.FirstOrDefault(c => string.Equals(c.Definition.Id, _selectedChampId, StringComparison.OrdinalIgnoreCase))
                    : null;
                ChampListBox.SelectedItem = match ?? champItems[0];
                _selectedChampId = (ChampListBox.SelectedItem as GraphicalChampItem)?.Definition.Id;
            }
        }
        finally
        {
            _suppressEvents = false;
        }

        PopulateChampGarageCombo();
        RefreshSelectedChampionshipDetails();
    }

    private void PopulateChampGarageCombo()
    {
        if (_state is null)
        {
            return;
        }

        var items = BuildSimpleGarageItems();
        var prevCarId = (ChampCarSelectCombo.SelectedItem as SimpleGarageItem)?.CarId ?? _selectedGarageCarId;

        _suppressEvents = true;
        try
        {
            ChampCarSelectCombo.Items.Clear();
            foreach (var item in items)
            {
                ChampCarSelectCombo.Items.Add(item);
            }

            if (items.Count > 0)
            {
                var idx = prevCarId is not null
                    ? items.FindIndex(i => string.Equals(i.CarId, prevCarId, StringComparison.OrdinalIgnoreCase))
                    : 0;
                ChampCarSelectCombo.SelectedIndex = idx >= 0 ? idx : 0;
            }
        }
        finally
        {
            _suppressEvents = false;
        }

        LoadSkinsIntoCombo(ChampCarSelectCombo, ChampSkinSelectCombo);
    }

    private void RefreshSelectedChampionshipDetails()
    {
        if (_state is null || ChampListBox.SelectedItem is not GraphicalChampItem champItem)
        {
            ChampRacesControl.ItemsSource = null;
            ChampLaunchBtn.IsEnabled = false;
            return;
        }

        var def = champItem.Definition;
        _state.Profile.ChampionshipProgress.TryGetValue(def.Id, out var progress);
        var activeRun = progress?.ActiveRun;

        ChampDetailTitle.Text = $"{def.Name}  •  {def.Category} (Diff {def.Difficulty})";
        ChampDetailDesc.Text = string.IsNullOrWhiteSpace(def.Description) ? "No description." : def.Description;

        var nextRaceIndex = activeRun?.NextRaceIndex ?? 0;
        var nextRace = nextRaceIndex >= 0 && nextRaceIndex < def.Races.Count ? def.Races[nextRaceIndex] : null;
        var effectiveConditions = nextRace?.OverrideEntryConditions ?? def.EntryConditions;
        ChampDetailRules.Text = $"Entry Rules: {FormatEntryConditions(effectiveConditions)}";
        ChampDetailPrizes.Text = $"Prizes: 🥇 {def.PrizeMoney.First:N0} Cr  |  🥈 {def.PrizeMoney.Second:N0} Cr  |  🥉 {def.PrizeMoney.Third:N0} Cr";

        // Prize car preview
        if (def.PrizeCar.Mode != PrizeCarMode.None && def.PrizeCar.CarIds.Count > 0)
        {
            ChampPrizeCarBox.Visibility = Visibility.Visible;
            var firstPrizeCarId = def.PrizeCar.CarIds[0];
            var prizeInfo = ResolveCarDisplay(firstPrizeCarId);
            ChampPrizeCarImage.Source = _state.ImageLoader.LoadThumbnail(prizeInfo.PreviewPath, 260);
            ChampPrizeCarName.Text = def.PrizeCar.CarIds.Count > 1
                ? $"{prizeInfo.DisplayName} (+{def.PrizeCar.CarIds.Count - 1})"
                : prizeInfo.DisplayName;
        }
        else
        {
            ChampPrizeCarBox.Visibility = Visibility.Collapsed;
        }

        // Visual Race Cards with Track Picture + Time Icon + Weather Icon + Adversaries button
        var raceCards = new List<GraphicalRaceCard>(def.Races.Count);
        for (var idx = 0; idx < def.Races.Count; idx++)
        {
            var race = def.Races[idx];
            var done = activeRun is not null && idx < activeRun.CompletedRaces.Count
                ? activeRun.CompletedRaces[idx]
                : null;

            string statusDisplay;
            Brush statusColor;
            Brush cardBorder;
            if (done is not null)
            {
                statusDisplay = $"P{done.Position} (+{done.PointsEarned} pts)";
                statusColor = EligibleBrush;
                cardBorder = CardNormalBorder;
            }
            else if (idx == nextRaceIndex)
            {
                statusDisplay = "NEXT RACE";
                statusColor = IneligibleBrush;
                cardBorder = RaceNextBorder;
            }
            else
            {
                statusDisplay = "Pending";
                statusColor = MutedBrush;
                cardBorder = CardNormalBorder;
            }

            var trackKey = string.IsNullOrEmpty(race.TrackConfigId)
                ? race.TrackId
                : $"{race.TrackId}/{race.TrackConfigId}";
            _state.TracksByKey.TryGetValue(trackKey, out var trackInfo);
            if (trackInfo is null && !string.IsNullOrEmpty(race.TrackConfigId))
            {
                _state.TracksByKey.TryGetValue(race.TrackId, out trackInfo);
            }

            var weatherDisp = WeatherAndTimeIconHelper.GetWeatherDisplay(race.WeatherId);
            var timeDisp = WeatherAndTimeIconHelper.GetTimeOfDayDisplay(race.TimeOfDay);

            var trackName = trackInfo?.DisplayName ?? trackKey;
            var trackLength = trackInfo is not null && trackInfo.LengthText != "-" ? $" • {trackInfo.LengthText}" : string.Empty;

            raceCards.Add(new GraphicalRaceCard
            {
                Race = race,
                RaceNumberText = $"RACE {idx + 1}",
                RaceName = race.Name,
                TrackDisplay = $"{trackName}{trackLength}",
                TimeDisplay = $"{timeDisp.Icon} {timeDisp.Label}",
                WeatherDisplay = $"{weatherDisp.Icon} {weatherDisp.Label}",
                LapsAndAiDisplay = race.AiCount > 0 ? $"🔄 {race.Laps} Laps • 🤖 {race.AiCount} AI ({race.AiLevel}%)" : $"🔄 {race.Laps} Laps • Solo",
                FirstPrizeDisplay = $"🥇 {race.Payouts.First:N0} Cr",
                StatusDisplay = statusDisplay,
                StatusColor = statusColor,
                CardBorder = cardBorder,
                TrackPreviewImage = _state.ImageLoader.LoadThumbnail(trackInfo?.PreviewImagePath, 280),
                TrackOutlineImage = _state.ImageLoader.LoadThumbnail(trackInfo?.OutlineImagePath, 96)
            });
        }

        ChampRacesControl.ItemsSource = raceCards;

        // Standings
        if (activeRun is not null)
        {
            ChampStandingsColumn.Width = new GridLength(240);
            ChampStandingsPanel.Visibility = Visibility.Visible;
            ChampAbandonBtn.Visibility = Visibility.Visible;
            ChampStandingsDataGrid.ItemsSource = BuildStandingsRows(activeRun);

            _suppressEvents = true;
            try
            {
                foreach (var carItem in ChampCarSelectCombo.Items.OfType<SimpleGarageItem>())
                {
                    if (string.Equals(carItem.CarId, activeRun.CarId, StringComparison.OrdinalIgnoreCase))
                    {
                        ChampCarSelectCombo.SelectedItem = carItem;
                        break;
                    }
                }
            }
            finally
            {
                _suppressEvents = false;
            }

            ChampCarSelectCombo.IsEnabled = false;
            LoadSkinsIntoCombo(ChampCarSelectCombo, ChampSkinSelectCombo);
        }
        else
        {
            ChampStandingsColumn.Width = new GridLength(0);
            ChampStandingsPanel.Visibility = Visibility.Collapsed;
            ChampAbandonBtn.Visibility = Visibility.Collapsed;
            ChampCarSelectCombo.IsEnabled = true;
        }

        UpdateChampLaunchState();
    }

    private void UpdateChampLaunchState()
    {
        if (_state is null || ChampListBox.SelectedItem is not GraphicalChampItem champItem)
        {
            ChampEligibilityLabel.Text = string.Empty;
            ChampSelectedCarImage.Source = null;
            ChampLaunchBtn.IsEnabled = false;
            return;
        }

        var def = champItem.Definition;
        _state.Profile.ChampionshipProgress.TryGetValue(def.Id, out var progress);
        var nextIndex = progress?.ActiveRun?.NextRaceIndex ?? 0;

        if (ChampCarSelectCombo.SelectedItem is SimpleGarageItem selectedCar)
        {
            var info = ResolveCarDisplay(selectedCar.CarId);
            var skin = ChampSkinSelectCombo.SelectedItem as string ?? selectedCar.PreferredSkinId;
            var preview = _state.ImageLoader.ResolveCarSkinPreviewPath(_state.AcRoot, selectedCar.CarId, skin, info.PreviewPath);
            ChampSelectedCarImage.Source = _state.ImageLoader.LoadThumbnail(preview, 220);
        }
        else
        {
            ChampSelectedCarImage.Source = null;
        }

        if (def.Races.Count == 0 || nextIndex >= def.Races.Count)
        {
            ChampEligibilityLabel.Foreground = IneligibleBrush;
            ChampEligibilityLabel.Text = "No races configured in this championship.";
            ChampLaunchBtn.IsEnabled = false;
            return;
        }

        var nextRace = def.Races[nextIndex];
        ChampLaunchBtn.Content = $"🏁 LAUNCH RACE {nextIndex + 1}/{def.Races.Count}";

        if (!_state.HasValidAcRoot)
        {
            ChampEligibilityLabel.Foreground = IneligibleBrush;
            ChampEligibilityLabel.Text = "Configure your Assetto Corsa folder first.";
            ChampLaunchBtn.IsEnabled = false;
            return;
        }

        if (ChampCarSelectCombo.SelectedItem is not SimpleGarageItem carItem)
        {
            ChampEligibilityLabel.Foreground = IneligibleBrush;
            ChampEligibilityLabel.Text = "No owned car selected. Buy a car from the Dealership first.";
            ChampLaunchBtn.IsEnabled = false;
            return;
        }

        if (!_state.CatalogById.TryGetValue(carItem.CarId, out var installedCar))
        {
            ChampEligibilityLabel.Foreground = IneligibleBrush;
            ChampEligibilityLabel.Text = $"Car '{carItem.CarId}' is not installed in Assetto Corsa.";
            ChampLaunchBtn.IsEnabled = false;
            return;
        }

        var trackKey = string.IsNullOrEmpty(nextRace.TrackConfigId)
            ? nextRace.TrackId
            : $"{nextRace.TrackId}/{nextRace.TrackConfigId}";
        if (string.IsNullOrWhiteSpace(nextRace.TrackId) || !_state.InstalledTrackKeys.Contains(trackKey))
        {
            ChampEligibilityLabel.Foreground = IneligibleBrush;
            ChampEligibilityLabel.Text = $"Track '{trackKey}' is not installed in Assetto Corsa.";
            ChampLaunchBtn.IsEnabled = false;
            return;
        }

        var conditions = nextRace.OverrideEntryConditions ?? def.EntryConditions;
        GetPackCarsById().TryGetValue(carItem.CarId, out var packCar);
        var eligibility = _state.EligibilityService.Check(carItem.CarId, conditions, packCar, installedCar);

        if (eligibility.IsEligible)
        {
            ChampEligibilityLabel.Foreground = EligibleBrush;
            ChampEligibilityLabel.Text = $"✔ Eligible: {carItem.DisplayName} meets all entry rules.";
            ChampLaunchBtn.IsEnabled = true;
        }
        else
        {
            ChampEligibilityLabel.Foreground = IneligibleBrush;
            ChampEligibilityLabel.Text = $"✖ Ineligible: {eligibility.Summary}";
            ChampLaunchBtn.IsEnabled = false;
        }
    }

    private void ChampListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        _selectedChampId = (ChampListBox.SelectedItem as GraphicalChampItem)?.Definition.Id;
        RefreshSelectedChampionshipDetails();
    }

    private void ChampCarSelectCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        LoadSkinsIntoCombo(ChampCarSelectCombo, ChampSkinSelectCombo);
        UpdateChampLaunchState();
    }

    private void ChampSkinSelectCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        if (ChampCarSelectCombo.SelectedItem is SimpleGarageItem item && ChampSkinSelectCombo.SelectedItem is string skinId)
        {
            _host?.SetPreferredSkin(item.CarId, skinId);
            UpdateChampLaunchState();
        }
    }

    private void ChampAbandonBtn_Click(object sender, RoutedEventArgs e)
    {
        if (ChampListBox.SelectedItem is GraphicalChampItem item)
        {
            _host?.AbandonChampionship(item.Definition.Id);
        }
    }

    private async void ChampLaunchBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_host is null || ChampListBox.SelectedItem is not GraphicalChampItem champ || ChampCarSelectCombo.SelectedItem is not SimpleGarageItem car)
        {
            return;
        }

        var skinId = ChampSkinSelectCombo.SelectedItem as string ?? car.AvailableSkins.FirstOrDefault() ?? string.Empty;
        await _host.LaunchChampionshipRaceAsync(champ.Definition, car.CarId, skinId);
    }

    // ==================== POTENTIAL ADVERSARIES OVERLAY ====================

    private void ViewAdversariesButton_Click(object sender, RoutedEventArgs e)
    {
        if (_state is null || sender is not FrameworkElement { Tag: GraphicalRaceCard card })
        {
            return;
        }

        var race = card.Race;
        AdversariesTitleText.Text = $"{race.Name} — Potential Opponents";
        AdversariesSubText.Text = race.AiCount > 0
            ? $"{race.AiCount} AI Opponent(s) • Skill {race.AiLevel}% • Aggression {race.AiAggression}%"
            : "Solo Event (0 AI Opponents)";

        var poolIds = race.OpponentCarIds.Where(id => !string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (poolIds.Count == 0)
        {
            AdversariesOneMakeNotice.Visibility = Visibility.Visible;
            AdversariesCardsControl.ItemsSource = null;
        }
        else
        {
            AdversariesOneMakeNotice.Visibility = Visibility.Collapsed;
            var adversaryCards = poolIds.Select(id =>
            {
                var info = ResolveCarDisplay(id);
                return new AdversaryCarCard
                {
                    DisplayName = info.DisplayName,
                    Brand = string.IsNullOrWhiteSpace(info.Brand) ? id : info.Brand,
                    BhpText = info.BhpText,
                    SpecsLine = $"{info.CarClass.ToUpperInvariant()} • {info.WeightText}",
                    PreviewImage = _state.ImageLoader.LoadThumbnail(info.PreviewPath, 280),
                    BrandBadgeImage = _state.ImageLoader.LoadThumbnail(info.BadgePath, 48)
                };
            }).ToList();
            AdversariesCardsControl.ItemsSource = adversaryCards;
        }

        AdversariesOverlay.Visibility = Visibility.Visible;
    }

    private void CloseAdversariesButton_Click(object sender, RoutedEventArgs e)
    {
        AdversariesOverlay.Visibility = Visibility.Collapsed;
    }

    // ==================== STANDALONE RACE PAGE ====================

    private void RefreshStandaloneRacePage()
    {
        if (_state is null)
        {
            return;
        }

        _suppressEvents = true;
        try
        {
            var prevTrack = StandaloneTrackCombo.SelectedItem as string;
            StandaloneTrackCombo.Items.Clear();
            var trackIds = _state.TracksByKey.Values.Select(t => t.TrackId).Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (var t in trackIds)
            {
                StandaloneTrackCombo.Items.Add(t);
            }

            if (StandaloneTrackCombo.Items.Count > 0)
            {
                var idx = prevTrack is not null ? trackIds.FindIndex(t => string.Equals(t, prevTrack, StringComparison.OrdinalIgnoreCase)) : 0;
                StandaloneTrackCombo.SelectedIndex = idx >= 0 ? idx : 0;
            }

            var prevWeather = StandaloneWeatherCombo.SelectedItem as string;
            StandaloneWeatherCombo.Items.Clear();
            foreach (var w in _state.Weathers)
            {
                StandaloneWeatherCombo.Items.Add(w);
            }

            if (StandaloneWeatherCombo.Items.Count > 0)
            {
                var target = prevWeather ?? _state.DefaultWeatherId;
                var idx = _state.Weathers.ToList().FindIndex(w => string.Equals(w, target, StringComparison.OrdinalIgnoreCase));
                StandaloneWeatherCombo.SelectedIndex = idx >= 0 ? idx : 0;
            }

            var items = BuildSimpleGarageItems();
            var prevCar = (StandaloneCarCombo.SelectedItem as SimpleGarageItem)?.CarId ?? _selectedGarageCarId;
            StandaloneCarCombo.Items.Clear();
            foreach (var item in items)
            {
                StandaloneCarCombo.Items.Add(item);
            }

            if (items.Count > 0)
            {
                var idx = prevCar is not null ? items.FindIndex(i => string.Equals(i.CarId, prevCar, StringComparison.OrdinalIgnoreCase)) : 0;
                StandaloneCarCombo.SelectedIndex = idx >= 0 ? idx : 0;
            }
        }
        finally
        {
            _suppressEvents = false;
        }

        PopulateStandaloneLayouts();
        UpdateStandaloneWeatherLabel();
        LoadSkinsIntoCombo(StandaloneCarCombo, StandaloneSkinCombo);
        UpdateStandaloneCarPreview();
        UpdateStandalonePurseAndButton();
    }

    private void PopulateStandaloneLayouts()
    {
        if (_state is null) return;
        _suppressEvents = true;
        try
        {
            StandaloneLayoutCombo.Items.Clear();
            if (StandaloneTrackCombo.SelectedItem is not string trackId)
            {
                StandaloneLayoutCombo.IsEnabled = false;
                return;
            }

            var configs = _state.TracksByKey.Values
                .Where(t => string.Equals(t.TrackId, trackId, StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(t.ConfigId))
                .Select(t => t.ConfigId)
                .OrderBy(c => c, StringComparer.OrdinalIgnoreCase)
                .ToList();

            if (configs.Count == 0)
            {
                StandaloneLayoutCombo.Items.Add("(default)");
                StandaloneLayoutCombo.SelectedIndex = 0;
                StandaloneLayoutCombo.IsEnabled = false;
            }
            else
            {
                foreach (var c in configs)
                {
                    StandaloneLayoutCombo.Items.Add(c);
                }

                StandaloneLayoutCombo.SelectedIndex = 0;
                StandaloneLayoutCombo.IsEnabled = true;
            }
        }
        finally
        {
            _suppressEvents = false;
        }

        UpdateStandaloneTrackPreview();
    }

    private void UpdateStandaloneTrackPreview()
    {
        if (_state is null || StandaloneTrackCombo.SelectedItem is not string trackId)
        {
            StandaloneTrackPreview.Source = null;
            StandaloneTrackOutline.Source = null;
            return;
        }

        var cfg = StandaloneLayoutCombo.SelectedItem as string;
        var key = string.IsNullOrEmpty(cfg) || cfg == "(default)" ? trackId : $"{trackId}/{cfg}";
        _state.TracksByKey.TryGetValue(key, out var info);
        if (info is null) _state.TracksByKey.TryGetValue(trackId, out info);

        StandaloneTrackPreview.Source = _state.ImageLoader.LoadThumbnail(info?.PreviewImagePath, 500);
        StandaloneTrackOutline.Source = _state.ImageLoader.LoadThumbnail(info?.OutlineImagePath, 128);
    }

    private void UpdateStandaloneWeatherLabel()
    {
        var w = StandaloneWeatherCombo.SelectedItem as string;
        var disp = WeatherAndTimeIconHelper.GetWeatherDisplay(w);
        StandaloneWeatherLabel.Text = $"WEATHER  {disp.Icon} {disp.Label}";
    }

    private void UpdateStandaloneCarPreview()
    {
        if (_state is null || StandaloneCarCombo.SelectedItem is not SimpleGarageItem car)
        {
            StandaloneCarPreview.Source = null;
            return;
        }

        var info = ResolveCarDisplay(car.CarId);
        var skin = StandaloneSkinCombo.SelectedItem as string ?? car.PreferredSkinId;
        var path = _state.ImageLoader.ResolveCarSkinPreviewPath(_state.AcRoot, car.CarId, skin, info.PreviewPath);
        StandaloneCarPreview.Source = _state.ImageLoader.LoadThumbnail(path, 420);
    }

    private void UpdateStandalonePurseAndButton()
    {
        if (_state is null) return;
        StandaloneLaunchBtn.IsEnabled = StandaloneCarCombo.SelectedItem is SimpleGarageItem
                                        && StandaloneTrackCombo.SelectedItem is string
                                        && _state.HasValidAcRoot;

        if (int.TryParse(StandaloneLapsBox.Text.Trim(), out var laps)
            && int.TryParse(StandaloneAiCountBox.Text.Trim(), out var aiCount)
            && int.TryParse(StandaloneAiLevelBox.Text.Trim(), out var aiLevel)
            && laps >= 1 && laps <= 99 && aiCount >= 0 && aiCount <= 19 && aiLevel >= 50 && aiLevel <= 100)
        {
            var purse = _state.RewardCalculator.EstimateFirstPlacePurse(laps, aiCount, aiLevel);
            StandalonePurseText.Text = $"Est. 1st Prize: {purse:N0} Cr (+15% Fastest Lap bonus)";
        }
        else
        {
            StandalonePurseText.Text = "Est. 1st Prize: -- Cr";
        }
    }

    private void StandaloneTrackCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_suppressEvents) PopulateStandaloneLayouts();
    }

    private void StandaloneLayoutCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_suppressEvents) UpdateStandaloneTrackPreview();
    }

    private void StandaloneWeatherCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_suppressEvents) UpdateStandaloneWeatherLabel();
    }

    private void StandaloneCarCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        LoadSkinsIntoCombo(StandaloneCarCombo, StandaloneSkinCombo);
        UpdateStandaloneCarPreview();
        UpdateStandalonePurseAndButton();
    }

    private void StandaloneSkinCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_suppressEvents) return;
        if (StandaloneCarCombo.SelectedItem is SimpleGarageItem car && StandaloneSkinCombo.SelectedItem is string skinId)
        {
            _host?.SetPreferredSkin(car.CarId, skinId);
            UpdateStandaloneCarPreview();
        }
    }

    private void StandaloneInputs_Changed(object sender, TextChangedEventArgs e)
    {
        if (IsLoaded && !_suppressEvents) UpdateStandalonePurseAndButton();
    }

    private async void StandaloneLaunchBtn_Click(object sender, RoutedEventArgs e)
    {
        if (_host is null
            || StandaloneCarCombo.SelectedItem is not SimpleGarageItem car
            || StandaloneTrackCombo.SelectedItem is not string trackId)
        {
            return;
        }

        if (!int.TryParse(StandaloneLapsBox.Text.Trim(), out var laps)
            || !int.TryParse(StandaloneAiCountBox.Text.Trim(), out var aiCount)
            || !int.TryParse(StandaloneAiLevelBox.Text.Trim(), out var aiLevel))
        {
            return;
        }

        var layout = StandaloneLayoutCombo.SelectedItem as string;
        var configId = string.IsNullOrEmpty(layout) || layout == "(default)" ? string.Empty : layout;
        var skinId = StandaloneSkinCombo.SelectedItem as string ?? car.AvailableSkins.FirstOrDefault() ?? string.Empty;
        var weatherId = StandaloneWeatherCombo.SelectedItem as string ?? _state?.DefaultWeatherId ?? "3_clear";

        await _host.LaunchStandaloneRaceAsync(
            car.CarId,
            skinId,
            trackId,
            configId,
            weatherId,
            Math.Clamp(laps, 1, 99),
            Math.Clamp(aiCount, 0, 19),
            Math.Clamp(aiLevel, 50, 100),
            StandaloneStartPosCombo.SelectedIndex);
    }

    // ==================== HISTORY ====================

    private void RefreshHistoryPage()
    {
        if (_state is null)
        {
            return;
        }

        var p = _state.Profile;
        HistorySummaryText.Text = $"{p.RacesCompleted} Races  •  {p.Wins} Wins  •  {p.Podiums} Podiums  •  Total Earned: {p.TotalEarnings:N0} Cr";
        GraphicalHistoryGrid.ItemsSource = p.RaceHistory.Select(r => new GraphicalHistoryRow(r)).ToList();
    }

    // ==================== HELPERS ====================

    private void SelectCarInRaceCombos(string carId)
    {
        _suppressEvents = true;
        try
        {
            foreach (var item in ChampCarSelectCombo.Items.OfType<SimpleGarageItem>())
            {
                if (string.Equals(item.CarId, carId, StringComparison.OrdinalIgnoreCase))
                {
                    ChampCarSelectCombo.SelectedItem = item;
                    break;
                }
            }

            foreach (var item in StandaloneCarCombo.Items.OfType<SimpleGarageItem>())
            {
                if (string.Equals(item.CarId, carId, StringComparison.OrdinalIgnoreCase))
                {
                    StandaloneCarCombo.SelectedItem = item;
                    break;
                }
            }
        }
        finally
        {
            _suppressEvents = false;
        }

        LoadSkinsIntoCombo(ChampCarSelectCombo, ChampSkinSelectCombo);
        LoadSkinsIntoCombo(StandaloneCarCombo, StandaloneSkinCombo);
        UpdateChampLaunchState();
        UpdateStandaloneCarPreview();
    }

    private List<SimpleGarageItem> BuildSimpleGarageItems()
    {
        if (_state is null) return new List<SimpleGarageItem>();
        return _state.Profile.OwnedCars.Select(owned =>
        {
            var info = ResolveCarDisplay(owned.CarId);
            return new SimpleGarageItem
            {
                CarId = owned.CarId,
                DisplayName = info.DisplayName,
                Brand = info.Brand,
                PreferredSkinId = owned.PreferredSkinId,
                AvailableSkins = info.Installed?.AvailableSkins ?? Array.Empty<string>()
            };
        }).ToList();
    }

    private void LoadSkinsIntoCombo(ComboBox carCombo, ComboBox skinCombo)
    {
        _suppressEvents = true;
        try
        {
            skinCombo.Items.Clear();
            if (carCombo.SelectedItem is not SimpleGarageItem car || car.AvailableSkins.Count == 0)
            {
                skinCombo.IsEnabled = false;
                return;
            }

            foreach (var s in car.AvailableSkins)
            {
                skinCombo.Items.Add(s);
            }

            skinCombo.IsEnabled = true;
            var idx = car.AvailableSkins.ToList().FindIndex(s =>
                string.Equals(s, car.PreferredSkinId, StringComparison.OrdinalIgnoreCase));
            skinCombo.SelectedIndex = idx >= 0 ? idx : 0;
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private Dictionary<string, CareerCarEntry> GetPackCarsById()
    {
        if (_state?.Package is null)
        {
            return new Dictionary<string, CareerCarEntry>(StringComparer.OrdinalIgnoreCase);
        }

        return _state.Package.CarList.Cars
            .GroupBy(c => c.CarId, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
    }

    private ResolvedCarInfo ResolveCarDisplay(string carId)
    {
        CarInfo? installed = null;
        _state?.CatalogById.TryGetValue(carId, out installed);
        GetPackCarsById().TryGetValue(carId, out var packCar);

        var displayName = !string.IsNullOrWhiteSpace(packCar?.DisplayName)
            ? packCar.DisplayName
            : (installed?.DisplayName ?? carId);
        var brand = !string.IsNullOrWhiteSpace(packCar?.Brand) ? packCar.Brand : (installed?.Brand ?? string.Empty);
        var carClass = !string.IsNullOrWhiteSpace(packCar?.CarClass) ? packCar.CarClass : (installed?.CarClass ?? "-");
        var drivetrain = !string.IsNullOrWhiteSpace(packCar?.Drivetrain) ? packCar.Drivetrain : (installed?.Drivetrain ?? string.Empty);
        var country = !string.IsNullOrWhiteSpace(packCar?.Country) ? packCar.Country : (installed?.Country ?? string.Empty);
        var year = packCar?.Year ?? installed?.Year;
        var bhpText = packCar?.Bhp.HasValue == true ? $"{packCar.Bhp.Value} bhp" : (installed?.BhpText ?? "-");
        var weightText = packCar?.WeightKg.HasValue == true ? $"{packCar.WeightKg.Value} kg" : (installed?.WeightText ?? "-");
        var price = packCar?.Price ?? installed?.Price ?? 0;

        return new ResolvedCarInfo(
            installed,
            displayName,
            brand,
            carClass,
            drivetrain,
            country,
            year,
            bhpText,
            weightText,
            price,
            installed?.PreviewImagePath,
            installed?.BadgeImagePath);
    }

    private List<StandingDisplayRow> BuildStandingsRows(ActiveChampionshipRun run)
    {
        var driver = _state?.Profile.DriverName ?? "Player";
        var entries = new List<(string Name, int Points, bool IsPlayer)> { (driver, run.PlayerPoints, true) };
        foreach (var kv in run.AiPoints)
        {
            entries.Add((kv.Key, kv.Value, false));
        }

        return entries
            .OrderByDescending(e => e.Points)
            .ThenByDescending(e => e.IsPlayer)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .Select((e, idx) => new StandingDisplayRow(idx + 1, e.IsPlayer ? $"{e.Name} (YOU)" : e.Name, e.Points))
            .ToList();
    }

    private static string FormatEntryConditions(RaceEntryConditions c)
    {
        if (!c.HasAnyRestriction) return "Open to all cars";
        var parts = new List<string>();
        if (c.AllowedCountries.Count > 0) parts.Add($"Country: {string.Join("/", c.AllowedCountries)}");
        if (c.AllowedBrands.Count > 0) parts.Add($"Brand: {string.Join("/", c.AllowedBrands)}");
        if (c.AllowedClasses.Count > 0) parts.Add($"Class: {string.Join("/", c.AllowedClasses)}");
        if (c.AllowedDrivetrains.Count > 0) parts.Add($"Drivetrain: {string.Join("/", c.AllowedDrivetrains)}");
        if (c.RequiredTags.Count > 0) parts.Add($"Tags: {string.Join("/", c.RequiredTags)}");
        if (c.MinBhp.HasValue || c.MaxBhp.HasValue) parts.Add($"BHP: {c.MinBhp?.ToString() ?? "0"}-{c.MaxBhp?.ToString() ?? "∞"}");
        if (c.MinWeightKg.HasValue || c.MaxWeightKg.HasValue) parts.Add($"Weight: {c.MinWeightKg?.ToString() ?? "0"}-{c.MaxWeightKg?.ToString() ?? "∞"} kg");
        if (c.MinYear.HasValue || c.MaxYear.HasValue) parts.Add($"Year: {c.MinYear?.ToString() ?? "*"}-{c.MaxYear?.ToString() ?? "*"}");
        if (c.AllowedCarIds.Count > 0) parts.Add($"Allowed: {string.Join(", ", c.AllowedCarIds)}");
        if (c.ExcludedCarIds.Count > 0) parts.Add($"Excluded: {string.Join(", ", c.ExcludedCarIds)}");
        return string.Join(" | ", parts);
    }

    // ==================== VIEW MODELS ====================

    private sealed record ResolvedCarInfo(
        CarInfo? Installed,
        string DisplayName,
        string Brand,
        string CarClass,
        string Drivetrain,
        string Country,
        int? Year,
        string BhpText,
        string WeightText,
        int Price,
        string? PreviewPath,
        string? BadgePath);

    private sealed class GraphicalGarageCard
    {
        public required OwnedCar Owned { get; init; }
        public CarInfo? Installed { get; init; }
        public required string CarId { get; init; }
        public required string DisplayName { get; init; }
        public required string Brand { get; init; }
        public required string Country { get; init; }
        public required string YearText { get; init; }
        public required string CarClass { get; init; }
        public required string Drivetrain { get; init; }
        public required string BhpText { get; init; }
        public required string WeightText { get; init; }
        public required int SellValue { get; init; }
        public required IReadOnlyList<string> AvailableSkins { get; init; }
        public BitmapImage? PreviewImage { get; init; }
        public BitmapImage? BrandBadgeImage { get; init; }
        public required string StatsLine { get; init; }
        public required Brush CardBackground { get; init; }
        public required Brush CardBorder { get; init; }
    }

    private sealed class GraphicalDealerCard
    {
        public required string CarId { get; init; }
        public CareerCarEntry? CareerEntry { get; init; }
        public CarInfo? Installed { get; init; }
        public bool IsOwned { get; init; }
        public required string DisplayName { get; init; }
        public required string Brand { get; init; }
        public required string CarClass { get; init; }
        public required string BhpText { get; init; }
        public required string WeightText { get; init; }
        public required string Drivetrain { get; init; }
        public required string YearText { get; init; }
        public required string Country { get; init; }
        public required string Notes { get; init; }
        public required string PriceDisplay { get; init; }
        public required string StatusText { get; init; }
        public required Brush StatusColor { get; init; }
        public required Visibility StatusBadgeVisibility { get; init; }
        public BitmapImage? PreviewImage { get; init; }
        public BitmapImage? BrandBadgeImage { get; init; }
        public string? BadgePath { get; init; }
        public required Brush CardBackground { get; set; }
        public required Brush CardBorder { get; set; }
    }

    private sealed class BrandListItem
    {
        public BrandListItem(string name, int count, BitmapImage? logoImage)
        {
            Name = name;
            CountText = count.ToString();
            LogoImage = logoImage;
        }

        public string Name { get; }
        public string CountText { get; }
        public BitmapImage? LogoImage { get; }
    }

    private sealed class GraphicalChampItem
    {
        public GraphicalChampItem(ChampionshipFileEntry entry, ChampionshipProgress? progress)
        {
            Definition = entry.Definition;
            Name = Definition.Name;
            Subtitle = $"{Definition.Category} • {Definition.Races.Count} race(s) • Diff {Definition.Difficulty}";
            if (progress?.ActiveRun is { } run)
            {
                StatusText = $"▶ In Progress: Race {run.NextRaceIndex + 1}/{Definition.Races.Count} ({run.PlayerPoints} pts)";
            }
            else if (progress is { Completions: > 0 })
            {
                StatusText = progress.BestStanding.HasValue
                    ? $"🏆 Best P{progress.BestStanding.Value} ({progress.Completions}x)"
                    : $"✔ Completed ({progress.Completions}x)";
            }
            else
            {
                StatusText = "Not started";
            }
        }

        public ChampionshipDefinition Definition { get; }
        public string Name { get; }
        public string Subtitle { get; }
        public string StatusText { get; }
    }

    private sealed class GraphicalRaceCard
    {
        public required ChampionshipRace Race { get; init; }
        public required string RaceNumberText { get; init; }
        public required string RaceName { get; init; }
        public required string TrackDisplay { get; init; }
        public required string TimeDisplay { get; init; }
        public required string WeatherDisplay { get; init; }
        public required string LapsAndAiDisplay { get; init; }
        public required string FirstPrizeDisplay { get; init; }
        public required string StatusDisplay { get; init; }
        public required Brush StatusColor { get; init; }
        public required Brush CardBorder { get; init; }
        public BitmapImage? TrackPreviewImage { get; init; }
        public BitmapImage? TrackOutlineImage { get; init; }
    }

    private sealed class AdversaryCarCard
    {
        public required string DisplayName { get; init; }
        public required string Brand { get; init; }
        public required string BhpText { get; init; }
        public required string SpecsLine { get; init; }
        public BitmapImage? PreviewImage { get; init; }
        public BitmapImage? BrandBadgeImage { get; init; }
    }

    private sealed class SimpleGarageItem
    {
        public required string CarId { get; init; }
        public required string DisplayName { get; init; }
        public required string Brand { get; init; }
        public required string PreferredSkinId { get; init; }
        public required IReadOnlyList<string> AvailableSkins { get; init; }
        public string DisplayLabel => string.IsNullOrWhiteSpace(Brand) ? DisplayName : $"{DisplayName} ({Brand})";
    }

    private sealed record StandingDisplayRow(int Rank, string DriverName, int Points);

    private sealed class GraphicalHistoryRow
    {
        public GraphicalHistoryRow(CareerRaceRecord record)
        {
            DateDisplay = record.CompletedAtUtc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
            EventDisplay = !string.IsNullOrWhiteSpace(record.ChampionshipName)
                ? $"{record.ChampionshipName} — {record.RaceName}"
                : "Single Race";
            CarName = string.IsNullOrWhiteSpace(record.CarName) ? record.CarId : record.CarName;
            TrackDisplay = string.IsNullOrWhiteSpace(record.TrackConfigId)
                ? record.TrackId
                : $"{record.TrackId} ({record.TrackConfigId})";
            FinishDisplay = $"P{record.Position}/{record.TotalDrivers}";
            LapsCompleted = record.LapsCompleted;
            AiDisplay = record.AiCount > 0 ? $"{record.AiCount} @ {record.AiLevel}%" : "Solo";
            BestLapDisplay = RaceResultReader.FormatLapTime(record.BestLapMs);
            FastestLapDisplay = record.FastestLap ? "★" : "-";
            RewardDisplay = $"+{record.CreditsEarned:N0} Cr";
        }

        public string DateDisplay { get; }
        public string EventDisplay { get; }
        public string CarName { get; }
        public string TrackDisplay { get; }
        public string FinishDisplay { get; }
        public int LapsCompleted { get; }
        public string AiDisplay { get; }
        public string BestLapDisplay { get; }
        public string FastestLapDisplay { get; }
        public string RewardDisplay { get; }
    }
}
