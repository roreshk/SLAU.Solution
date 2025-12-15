using System;
using System.Threading.Tasks;
using System.Windows;
using Microsoft.Win32;
using SLAU.Client.ViewModels;
using SLAU.Shared.Models;
using SLAU.Shared.Services;

namespace SLAU.Client
{
    public partial class MainWindow : Window
    {
        private readonly MainViewModel _viewModel;

        public MainWindow()
        {
            try
            {
                InitializeComponent();
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка инициализации XAML: {ex.Message}\n\n{ex}", 
                    "Ошибка XAML", MessageBoxButton.OK, MessageBoxImage.Error);
                throw;
            }
            
            try
            {
                _viewModel = new MainViewModel();
                DataContext = _viewModel;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Ошибка инициализации ViewModel: {ex.Message}\n\n{ex}", 
                    "Ошибка ViewModel", MessageBoxButton.OK, MessageBoxImage.Error);
                throw;
            }
        }

        private void LoadMatrix_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Текстовые файлы (*.txt)|*.txt|Все файлы (*.*)|*.*"
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    _viewModel.LoadMatrix(dialog.FileName);
                    MessageBox.Show("Матрица успешно загружена", "Успех", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Ошибка загрузки матрицы: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void LoadFreeTerms_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Текстовые файлы (*.txt)|*.txt|Все файлы (*.*)|*.*"
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    _viewModel.LoadFreeTerms(dialog.FileName);
                    MessageBox.Show("Свободные члены успешно загружены", "Успех", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Ошибка загрузки свободных членов: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private void LoadNodes_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new OpenFileDialog
            {
                Filter = "Текстовые файлы (*.txt)|*.txt|Все файлы (*.*)|*.*"
            };

            if (dialog.ShowDialog() == true)
            {
                try
                {
                    _viewModel.LoadNodes(dialog.FileName);
                    MessageBox.Show("Узлы успешно загружены", "Успех", MessageBoxButton.OK, MessageBoxImage.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show($"Ошибка загрузки узлов: {ex.Message}", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }

        private async void SolveDistributed_Click(object sender, RoutedEventArgs e)
        {
            await _viewModel.SolveDistributedAsync();
        }

        private async void SolveLinear_Click(object sender, RoutedEventArgs e)
        {
            await _viewModel.SolveLinearAsync();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            _viewModel.Cancel();
        }

        private void GenerateRandom_Click(object sender, RoutedEventArgs e)
        {
            _viewModel.GenerateRandomSystem();
        }

        private void GenerateMatrix_Click(object sender, RoutedEventArgs e)
        {
            _viewModel.GenerateMatrixWithDialog();
        }

        private async void LoadWorkers_Click(object sender, RoutedEventArgs e)
        {
            await _viewModel.LoadWorkersFromCoordinatorAsync();
        }

        private async void CompareMethods_Click(object sender, RoutedEventArgs e)
        {
            await _viewModel.CompareMethodsAsync();
        }

        private async void SolveMultiple_Click(object sender, RoutedEventArgs e)
        {
            await _viewModel.SolveMultipleWorkersAsync();
        }
    }
}

